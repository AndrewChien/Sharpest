using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private sealed partial class BodyBinder
    {
        private sealed record LambdaResult(ExpressionSyntax? Syntax, Scope Scope, HirExpression? Value,
            Dictionary<ExpressionSyntax, HirExpression> Elements, HirReturn? Return = null);
        private sealed record LambdaInput(BodyBinder Binder, FunctionSymbol Context, IReadOnlyList<VariableSymbol> Parameters,
            IReadOnlyList<LambdaResult> Results, HirBlock? Block, IReadOnlyList<VariableSymbol> Outputs);
        private readonly Dictionary<AnonymousFunctionExpressionSyntax, LambdaInput> lambdaInputs = [];
        private List<LambdaResult>? lambdaResults;
        private TypeSymbol[] lambdaResultTargets = [];

        private static DelegateTypeSymbol? LambdaTarget(TypeSymbol type) =>
            type as DelegateTypeSymbol ?? (type as VariantTypeSymbol)?.ValueType as DelegateTypeSymbol;

        private bool MatchesLambdaParameters(AnonymousFunctionExpressionSyntax syntax, DelegateTypeSymbol type) => MatchesLambdaParameters(syntax, type.Invoke);

        private bool MatchesLambdaParameters(AnonymousFunctionExpressionSyntax syntax, FunctionSymbol signature)
        {
            var parameters = AnonymousParameters(syntax);
            if (parameters is null) return signature.Parameters.All(parameter => parameter.Mode != ParameterMode.Out);
            return parameters.Length == signature.Parameters.Count && parameters.Select((parameter, index) =>
                DelegateParameterMode(parameter) == signature.Parameters[index].Mode && (!signature.Parameters[index].IsScoped || LambdaParameterScope(parameter, signature.Parameters[index])) && (parameter.Type is null ||
                frontend.BindType(parameter.Type, false, function.Container) == signature.Parameters[index].Type)).All(matches => matches);
        }

        private static bool MatchesLambdaReturnMode(AnonymousFunctionExpressionSyntax syntax, ParameterMode mode)
        {
            if (syntax is ParenthesizedLambdaExpressionSyntax { ReturnType: { } result })
                return mode == (result is not RefTypeSyntax reference ? ParameterMode.Value :
                    reference.ReadOnlyKeyword.IsKind(SyntaxKind.ReadOnlyKeyword) ? ParameterMode.In : ParameterMode.Ref);
            if (syntax.Body is ExpressionSyntax expression)
                return (expression is RefExpressionSyntax) == (mode != ParameterMode.Value);
            return syntax.Body.DescendantNodes(node => node is not AnonymousFunctionExpressionSyntax and not LocalFunctionStatementSyntax)
                .OfType<ReturnStatementSyntax>().All(statement =>
                    (statement.Expression is RefExpressionSyntax) == (mode != ParameterMode.Value));
        }

        private bool HasLambdaArgumentConversion(AnonymousFunctionExpressionSyntax syntax, TypeSymbol target)
        {
            if (LambdaTarget(target) is not { } type || !MatchesLambdaReturnMode(syntax, type.Invoke.ReturnMode) ||
                !MatchesLambdaReturnSignature(syntax, type) || !MatchesLambdaParameters(syntax, type))
                return false;
            if (!lambdaInputs.TryGetValue(syntax, out var input)) return true;
            if (input.Context.ReturnMode != type.Invoke.ReturnMode) return false;
            if (input.Block is not null && type.Invoke.ReturnType != TypeSymbol.Void &&
                (input.Binder.LambdaFlow(input.Block) & 1) != 0) return false;
            if (type.Invoke.ReturnMode != ParameterMode.Value)
                return input.Results.All(result => result.Syntax is RefExpressionSyntax && result.Value?.Type == type.Invoke.ReturnType);
            return input.Results.All(result => input.Binder.HasLambdaResultConversion(result, type.Invoke.ReturnType, input.Block is not null));
        }

        private bool HasLambdaResultConversion(LambdaResult result, TypeSymbol target, bool block)
        {
            var previous = scope;
            scope = result.Scope;
            try
            {
                if (result.Syntax is null) return target == TypeSymbol.Void;
                if (target == TypeSymbol.Void) return !block && IsLambdaStatementExpression(result.Syntax);
                if (result.Value?.Type == TypeSymbol.Void) return false;
                if (result.Value is null) return AcceptsContextualConstructorArgument(result.Syntax, target);
                return WithoutParentheses(result.Syntax) switch
                {
                    SwitchExpressionSyntax selection => HasSwitchArgumentConversion(selection, target),
                    TupleExpressionSyntax tuple => HasConstructorTupleConversion(tuple, target, result.Elements),
                    _ => HasConstructorArgumentConversion(result.Value.Type, target, result.Syntax)
                };
            }
            finally { scope = previous; }
        }

        private void PrepareLambdaArgument(ExpressionSyntax expression, TypeSymbol[] targets)
        {
            switch (WithoutParentheses(expression))
            {
                case ConditionalExpressionSyntax choice:
                    PrepareLambdaArgument(choice.WhenTrue, targets);
                    PrepareLambdaArgument(choice.WhenFalse, targets);
                    return;
                case TupleExpressionSyntax tuple:
                    var tuples = targets.Select(ConstructorTupleTarget).OfType<NamedTypeSymbol>()
                        .Where(type => type.Fields.Count == tuple.Arguments.Count).ToArray();
                    for (int i = 0; i < tuple.Arguments.Count; i++)
                        PrepareLambdaArgument(tuple.Arguments[i].Expression, tuples.Select(type => type.Fields[i].Type).Distinct().ToArray());
                    return;
                case SwitchExpressionSyntax selection when switchInputs.TryGetValue(selection, out var prepared):
                    var previous = scope;
                    try
                    {
                        foreach (var arm in prepared.Values)
                        {
                            scope = arm.Scope;
                            PrepareLambdaArgument(arm.Syntax, targets);
                        }
                    }
                    finally { scope = previous; }
                    return;
                case AnonymousFunctionExpressionSyntax lambda when
                    lambda is not ParenthesizedLambdaExpressionSyntax { ReturnType: not null } && !lambdaInputs.ContainsKey(lambda):
                    PrepareLambdaInput(lambda, targets.Select(LambdaTarget).OfType<DelegateTypeSymbol>().Select(type => type.Invoke).ToArray());
                    return;
            }
        }

        private void PrepareLambdaInput(AnonymousFunctionExpressionSyntax lambda, IReadOnlyList<FunctionSymbol> signatures)
        {
            var types = signatures
                .Where(type => MatchesLambdaParameters(lambda, type) && MatchesLambdaReturnMode(lambda, type.ReturnMode)).ToArray();
            var supplied = AnonymousParameters(lambda);
            if (types.Length == 0 || types.Any(type => type.ReturnMode != types[0].ReturnMode || supplied is not null &&
                !type.Parameters.Select(p => (p.Type, p.Mode, p.IsScoped)).SequenceEqual(types[0].Parameters.Select(p => (p.Type, p.Mode, p.IsScoped))))) return;
            var floor = frontend.nextVariable;
            var parameters = (supplied ?? []).Select((p, i) => new VariableSymbol(frontend.nextVariable++, p.Identifier.ValueText,
                types[0].Parameters[i].Type, SourceLocation.At(p), types[0].Parameters[i].Mode) { IsScoped = LambdaParameterScope(p, types[0].Parameters[i]) }).ToArray();
            // This context supplies lexical and generic identity only. It is never a function address or emitted body.
            var context = new FunctionSymbol(-1, "<lambda-input>", function.Container, TypeSymbol.Void, parameters,
                SourceLocation.At(lambda), ReturnMode: types[0].ReturnMode);
            if (frontend.genericBindings.TryGetValue(function, out var binding)) frontend.genericBindings.Add(context, binding);
            var binder = CreateAnonymousBinder(context, floor, lambda);
            foreach (var parameter in parameters) binder.scope.Locals.TryAdd(parameter.Name, parameter);
            binder.lambdaResults = [];
            binder.lambdaResultTargets = types.Select(type => type.ReturnType).ToArray();
            HirBlock? block = null;
            IReadOnlyList<VariableSymbol> outputs = [];
            if (lambda.Body is BlockSyntax body) block = binder.BindBlock(body, false);
            else
                binder.BindOutputLocals(() => binder.CollectLambdaResult((ExpressionSyntax)lambda.Body, null), out outputs);
            lambdaInputs.Add(lambda, new(binder, context, parameters, binder.lambdaResults.ToArray(), block, outputs));
            binder.lambdaResults = null;
        }

        private HirReturn CollectLambdaResult(ExpressionSyntax? expression, SyntaxNode? context)
        {
            var elements = new Dictionary<ExpressionSyntax, HirExpression>();
            var value = expression is null ? null : function.ReturnMode == ParameterMode.Value
                ? InferLambdaResult(expression, lambdaResultTargets, elements)
                : expression is RefExpressionSyntax reference ? BindExpression(reference.Expression) : null;
            var statement = new HirReturn(value, SourceLocation.At(context ?? expression!), function.ReturnMode);
            lambdaResults!.Add(new(expression, scope, value, elements, statement));
            return statement;
        }

        private HirExpression? InferLambdaResult(ExpressionSyntax expression, TypeSymbol[] targets,
            Dictionary<ExpressionSyntax, HirExpression> elements)
        {
            var syntax = WithoutParentheses(expression);
            if (syntax is ConditionalExpressionSyntax conditional) return InferConditionalArgument(conditional, elements, []);
            if (syntax is SwitchExpressionSyntax selection)
                return InferSwitchArgument(selection, []) is null ? null : BindExpression(expression);
            if (syntax is TupleExpressionSyntax tuple)
            {
                InferConstructorTupleElements(tuple, targets, elements, []);
                foreach (var argument in tuple.Arguments)
                    if (!elements.ContainsKey(argument.Expression) && InferLambdaResult(argument.Expression, [], elements) is { } value)
                        elements.Add(argument.Expression, value);
                return AllElementsBound(tuple) ? BindConstructorTupleExpression(expression, null, elements) : null;
            }
            if (NeedsConstructorArgumentTarget(syntax, false, targets) || NeedsDelegateTarget(syntax) && ResolveConstantValue(syntax) is null)
                return null;
            return BindExpression(expression);

            bool AllElementsBound(TupleExpressionSyntax tuple) => tuple.Arguments.All(argument =>
                elements.ContainsKey(argument.Expression) || WithoutParentheses(argument.Expression) is TupleExpressionSyntax nested && AllElementsBound(nested));
        }

        private static bool IsLambdaStatementExpression(ExpressionSyntax expression) =>
            expression is InvocationExpressionSyntax or AssignmentExpressionSyntax or ObjectCreationExpressionSyntax or ImplicitObjectCreationExpressionSyntax ||
            expression.Kind() is SyntaxKind.PreIncrementExpression or SyntaxKind.PreDecrementExpression or SyntaxKind.PostIncrementExpression or SyntaxKind.PostDecrementExpression;

        private int CompareLambdaResultConversions(AnonymousFunctionExpressionSyntax syntax, TypeSymbol left, TypeSymbol right)
        {
            var first = LambdaTarget(left); var second = LambdaTarget(right);
            if (first is null || second is null) return 2;
            var forward = BetterConstructorTarget(left, right); var backward = BetterConstructorTarget(right, left);
            if (forward != backward) return forward ? 1 : -1;
            if (!lambdaInputs.TryGetValue(syntax, out var input)) return 2;
            if (first.Invoke.ReturnType == second.Invoke.ReturnType) return 0;
            var natural = input.Binder.InferLambdaReturnType(input);
            if (natural is not null)
            {
                if (natural == first.Invoke.ReturnType) return 1;
                if (natural == second.Invoke.ReturnType) return -1;
            }
            if (input.Results.Any(result => result.Syntax is not null && result.Value is null)) return 2;
            if (first.Invoke.ReturnType == TypeSymbol.Void) return -1;
            if (second.Invoke.ReturnType == TypeSymbol.Void) return 1;
            bool better = false, worse = false;
            var previous = input.Binder.scope;
            try
            {
                foreach (var result in input.Results)
                {
                    if (result.Syntax is null) return 2;
                    input.Binder.scope = result.Scope;
                    var comparison = input.Binder.CompareConstructorConversions(result.Syntax, first.Invoke.ReturnType, second.Invoke.ReturnType,
                        result.Value, result.Elements);
                    if (comparison == 2) return 2;
                    better |= comparison == 1;
                    worse |= comparison == -1;
                }
            }
            finally { input.Binder.scope = previous; }
            return better == worse ? 0 : better ? 1 : -1;
        }

        private TypeSymbol? InferLambdaReturnType(LambdaInput input)
        {
            if (input.Context.ReturnMode != ParameterMode.Value)
                return input.Results.Select(result => result.Value?.Type).OfType<TypeSymbol>().FirstOrDefault(type =>
                    input.Results.All(result => result.Syntax is RefExpressionSyntax && result.Value?.Type == type));
            if (input.Block is null) return input.Results[0].Value?.Type;
            var candidates = input.Results.Select(result => result.Value?.Type).OfType<TypeSymbol>().Distinct().Where(type =>
                input.Results.All(result => result.Value is { } value ? HasConstructorArgumentConversion(value.Type, type, null)
                    : result.Syntax is not null && HasLambdaResultConversion(result, type, true))).ToArray();
            if (candidates.Length == 0) return input.Results.All(result => result.Syntax is null) ? TypeSymbol.Void : null;
            var natural = candidates[0];
            foreach (var type in candidates.Skip(1))
            {
                natural = frontend.ConditionalIdentity(natural, type, input.Context.Location);
                if (natural is null) return null;
            }
            return natural;
        }

        private HirBlock CompleteLambdaInput(AnonymousFunctionExpressionSyntax syntax, FunctionSymbol symbol, LambdaInput input)
        {
            function = symbol;
            var body = input.Block is null ? CompleteResult(input.Results.Single()) : (HirBlock)CompleteStatement(input.Block);
            frontend.genericBindings.Remove(input.Context);
            return input.Outputs.Count == 0 ? body : new HirBlock([..input.Outputs.Select(OutputDeclaration), body], body.Location, CreatesScope: false);

            HirBlock CompleteResult(LambdaResult result) => (HirBlock)BindOutputStatement(() =>
            {
                var previous = scope;
                scope = result.Scope;
                try
                {
                    if (result.Syntax is null) return new HirBlock([BindReturn(null, syntax)], SourceLocation.At(syntax), CreatesScope: false);
                    var expression = result.Syntax;
                    if (result.Value is null) return input.Block is not null ? new HirBlock([BindReturn(expression, expression)], SourceLocation.At(expression), CreatesScope: false)
                        : symbol.ReturnType == TypeSymbol.Void ? BindVoidExpressionBody(expression) : BindExpressionBody(expression);
                    if (symbol.ReturnMode != ParameterMode.Value)
                        return new HirBlock([BindReferenceReturn(result.Value, expression)], SourceLocation.At(expression), CreatesScope: false);
                    if (symbol.ReturnType == TypeSymbol.Void)
                    {
                        if (input.Block is not null || !IsLambdaStatementExpression(expression)) diagnostics.Report("SHP1004", "void lambda 的表达式体需要合法的语句表达式。", expression);
                        return new HirBlock([new HirExpressionStatement(result.Value, SourceLocation.At(expression))], SourceLocation.At(expression), CreatesScope: false);
                    }
                    var value = WithoutParentheses(expression) is TupleExpressionSyntax
                        ? BindConstructorTupleExpression(expression, symbol.ReturnType, result.Elements)
                        : WithoutParentheses(expression) is SwitchExpressionSyntax ||
                            symbol.ReturnType.IsBorrowedValue && WithoutParentheses(expression) is ConditionalExpressionSyntax
                            ? BindExpression(expression, symbol.ReturnType) : ConvertExpression(result.Value, expression, symbol.ReturnType);
                    RequireType(value, symbol.ReturnType, expression);
                    return new HirBlock([new HirReturn(value, value.Location)], value.Location, CreatesScope: false);
                }
                finally { scope = previous; }
            });

            HirStatement CompleteStatement(HirStatement statement) => statement switch
            {
                HirReturn ret => CompleteResult(input.Results.Single(result => ReferenceEquals(result.Return, ret))),
                HirBlock block => block with { Statements = block.Statements.Select(CompleteStatement).ToArray() },
                HirIf branch => branch with { Then = CompleteStatement(branch.Then), Else = branch.Else is null ? null : CompleteStatement(branch.Else) },
                HirWhile loop => loop with { Body = CompleteStatement(loop.Body) },
                HirDoWhile loop => loop with { Body = CompleteStatement(loop.Body) },
                HirFor loop => loop with { Body = CompleteStatement(loop.Body) },
                HirForEach loop => loop with { Body = CompleteStatement(loop.Body) },
                HirSwitchStatement selection => selection with { Sections = selection.Sections.Select(section => section with { Body = (HirBlock)CompleteStatement(section.Body) }).ToArray() },
                _ => statement
            };
        }

        // Exit bits: normal completion, break, continue, and a switch-section jump.
        private int LambdaFlow(HirStatement statement)
        {
            switch (statement)
            {
                case HirReturn: return 0;
                case HirBreak: return 2;
                case HirContinue: return 4;
                case HirGotoCase: return 8;
                case HirBlock block:
                    int exits = 1;
                    foreach (var child in block.Statements)
                        if ((exits & 1) != 0) exits = (exits & ~1) | LambdaFlow(child);
                    return exits;
                case HirIf branch:
                    return branch.Condition is HirConstant constant
                        ? constant.Value != 0 ? LambdaFlow(branch.Then) : branch.Else is null ? 1 : LambdaFlow(branch.Else)
                        : LambdaFlow(branch.Then) | (branch.Else is null ? 1 : LambdaFlow(branch.Else));
                case HirWhile loop:
                    return Loop(loop.Body, loop.Condition, false);
                case HirDoWhile loop:
                    return Loop(loop.Body, loop.Condition, true);
                case HirFor loop:
                    return Loop(loop.Body, loop.Condition, false);
                case HirForEach: return 1;
                case HirSwitchStatement selection:
                    var sections = selection.Sections.Select(section => LambdaFlow(section.Body)).ToArray();
                    // A goto case may reach any section. Preserve an exit if any destination can complete.
                    var combined = sections.Aggregate(selection.Exhaustive ? 0 : 1, (a, b) => a | b);
                    return (combined & 4) | ((combined & 3) != 0 ? 1 : 0);
                default: return 1;
            }

            int Loop(HirStatement body, HirExpression? condition, bool first)
            {
                var test = condition as HirConstant;
                if (!first && test is { Value: 0 }) return 1;
                var flow = LambdaFlow(body);
                return (flow & 8) | ((flow & 2) != 0 || (condition is not null && test is not { Value: not 0 }) &&
                    (!first || (flow & 5) != 0) ? 1 : 0);
            }
        }
    }
}

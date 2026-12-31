using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    // Deferred instances bind in the declaration's lexical and type environment.
    private sealed record LocalFunctionContext(LocalFunctionStatementSyntax Syntax, Scope Scope,
        IReadOnlyDictionary<string, TypeSymbol>? TypeArguments);
    private readonly List<(FunctionSymbol Symbol, LocalFunctionContext Context)> localFunctionInstances = [];

    private HirFunction BindLocalFunctionBody(FunctionSymbol symbol, LocalFunctionContext context)
    {
        if (genericMethods.ContainsKey(symbol)) timings?.RecordGenericDefinition(symbol.FullName);
        var previous = activeTypeArguments;
        var depth = activeGenericDepth;
        var wasOpen = bindingOpenTemplate;
        var binding = genericBindings.GetValueOrDefault(symbol);
        activeTypeArguments = context.TypeArguments;
        bindingOpenTemplate = IsOpenFunction(symbol);
        if (context.Syntax.TypeParameterList is { } list && binding is not null)
        {
            var map = activeTypeArguments is null ? new Dictionary<string, TypeSymbol>() : new(activeTypeArguments);
            foreach (var pair in list.Parameters.Zip(binding.Arguments)) map[pair.First.Identifier.ValueText] = pair.Second;
            activeTypeArguments = map;
        }
        if (binding is not null) activeGenericDepth = binding.Depth;
        var measured = context.Syntax.TypeParameterList is not null && binding is { IsOpen: false };
        using var timing = measured ? timings?.Measure($"frontend.generic-instance:{symbol.FullName}") : null;
        var start = measured && timings is not null ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
        try { return new(symbol, new BodyBinder(this, diagnostics, symbol).BindLocalBody(context.Syntax, context.Scope)); }
        finally
        {
            if (measured && timings is not null)
                timings.RecordGenericBinding(symbol, System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds, binding!.Definition!.Symbol.FullName);
            activeTypeArguments = previous; activeGenericDepth = depth; bindingOpenTemplate = wasOpen;
        }
    }

    private sealed partial class BodyBinder
    {
        private Scope? captureScope;

        private List<(FunctionSymbol Symbol, LocalFunctionStatementSyntax Syntax)> CollectLocalFunctions(BlockSyntax block)
        {
            var result = new List<(FunctionSymbol, LocalFunctionStatementSyntax)>();
            foreach (var syntax in block.Statements.OfType<LocalFunctionStatementSyntax>())
            {
                var name = syntax.Identifier.ValueText;
                if (!syntax.Modifiers.Any(SyntaxKind.StaticKeyword) || syntax.Modifiers.Count != 1 ||
                    syntax.TypeParameterList is null && syntax.ConstraintClauses.Count != 0 || syntax.AttributeLists.Count != 0 ||
                    syntax.Body is null && syntax.ExpressionBody is null)
                    diagnostics.Report("SHP3059", "当前局部函数需要 static 和函数体；属性与其他修饰符尚未开放。", syntax);
                if (scope.Declares(name) || scope.Descendants.Contains(name))
                    diagnostics.Report("SHP1003", "局部函数名称与已有声明空间冲突；局部重载尚未开放。", syntax);
                var previous = frontend.activeTypeArguments;
                var typeParameters = syntax.TypeParameterList is null ? []
                    : frontend.CollectTypeParameters(syntax.TypeParameterList, syntax.ConstraintClauses);
                try
                {
                    if (typeParameters.Count != 0)
                    {
                        var map = previous is null ? new Dictionary<string, TypeSymbol>() : new(previous);
                        foreach (var parameter in typeParameters) map[parameter.Name] = parameter;
                        frontend.activeTypeArguments = map;
                        frontend.BindInterfaceConstraints(typeParameters, syntax.ConstraintClauses, function.Container);
                    }
                    var reference = syntax.ReturnType as RefTypeSyntax;
                    var mode = reference is null ? ParameterMode.Value : reference.ReadOnlyKeyword.IsKind(SyntaxKind.ReadOnlyKeyword)
                        ? ParameterMode.In : ParameterMode.Ref;
                    var returnType = frontend.BindType(reference?.Type ?? syntax.ReturnType, reference is null, function.Container);
                    if (returnType.IsBorrowedValue && mode != ParameterMode.Value)
                        diagnostics.Report("SHP3013", "视图按值返回；ref 视图句柄返回尚未开放。", syntax.ReturnType);
                    var parameters = new List<VariableSymbol>();
                    foreach (var parameter in syntax.ParameterList.Parameters)
                    {
                        var parameterMode = DelegateParameterMode(parameter);
                        var type = frontend.BindType(parameter.Type!, false, function.Container);
                        if (parameter.Default is not null || parameter.AttributeLists.Count != 0 || parameter.Modifiers.Count > 1 ||
                            parameter.Modifiers.Any(m => !m.IsKind(SyntaxKind.InKeyword) && !m.IsKind(SyntaxKind.RefKeyword) && !m.IsKind(SyntaxKind.OutKeyword)))
                            diagnostics.Report("SHP3059", "局部函数形参支持按值和 in/ref/out，不支持可选参数、属性或其他修饰符。", parameter);
                        if (type.IsBorrowedValue && parameterMode != ParameterMode.Value)
                            diagnostics.Report("SHP3013", "视图形参按值重借用，不支持 in/ref/out 视图句柄。", parameter);
                        if (parameters.Any(p => p.Name == parameter.Identifier.ValueText))
                            diagnostics.Report("SHP1003", "局部函数形参名称重复。", parameter);
                        parameters.Add(new(frontend.nextVariable++, parameter.Identifier.ValueText, type, SourceLocation.At(parameter), parameterMode));
                    }
                    var symbol = new FunctionSymbol(frontend.functions.Count, "<local" + frontend.functions.Count + ":" + name + ">",
                        function.Container, returnType, parameters, SourceLocation.At(syntax), ReturnMode: mode)
                        { TypeArguments = typeParameters };
                    frontend.functions.Add(symbol.FullName, symbol);
                    if (typeParameters.Count != 0)
                    {
                        var context = new LocalFunctionContext(syntax, scope, previous);
                        var definition = new GenericMethod(symbol, syntax, typeParameters, context);
                        frontend.genericMethods.Add(symbol, definition);
                        frontend.genericBindings.Add(symbol, new(definition, typeParameters, symbol.Name, frontend.activeGenericDepth));
                    }
                    else if (frontend.genericBindings.TryGetValue(function, out var binding)) frontend.genericBindings.Add(symbol, binding);
                    scope.Functions.TryAdd(name, symbol);
                    result.Add((symbol, syntax));
                }
                finally { frontend.activeTypeArguments = previous; }
            }
            return result;
        }

        private void BindLocalFunction(FunctionSymbol symbol, LocalFunctionStatementSyntax syntax)
        {
            frontend.nestedFunctions.Add(frontend.BindLocalFunctionBody(symbol, new(syntax, scope, frontend.activeTypeArguments)));
        }

        public HirBlock BindLocalBody(LocalFunctionStatementSyntax syntax, Scope declarationScope)
        {
            scope = new Scope(declarationScope);
            captureScope = declarationScope;
            foreach (var parameter in function.Parameters) scope.Locals.TryAdd(parameter.Name, parameter);
            return syntax.Body is { } block ? BindBlock(block, false)
                : syntax.ExpressionBody is { } arrow ? function.ReturnType == TypeSymbol.Void
                    ? BindVoidExpressionBody(arrow.Expression) : BindExpressionBody(arrow.Expression)
                : new HirBlock([], SourceLocation.At(syntax));
        }

        private HirBlock BindVoidExpressionBody(ExpressionSyntax expression) => (HirBlock)BindOutputStatement(() =>
        {
            if (expression is not (InvocationExpressionSyntax or AssignmentExpressionSyntax or ObjectCreationExpressionSyntax or ImplicitObjectCreationExpressionSyntax) &&
                !expression.IsKind(SyntaxKind.PreIncrementExpression) && !expression.IsKind(SyntaxKind.PreDecrementExpression) &&
                !expression.IsKind(SyntaxKind.PostIncrementExpression) && !expression.IsKind(SyntaxKind.PostDecrementExpression))
                diagnostics.Report("SHP1004", "void lambda／局部函数的表达式体需要合法的语句表达式。", expression);
            return new HirBlock([new HirExpressionStatement(BindExpression(expression), SourceLocation.At(expression))], SourceLocation.At(expression));
        });
    }
}

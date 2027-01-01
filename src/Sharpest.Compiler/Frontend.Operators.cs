using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private readonly HashSet<NamedTypeSymbol> collectedOperators = [];
    private readonly Dictionary<(NamedTypeSymbol Owner, SyntaxKind Token, int Arity), List<FunctionSymbol>> operators = [];
    private readonly List<(FunctionSymbol Symbol, OperatorDeclarationSyntax Syntax)> operatorDeclarations = [];
    private sealed record OperatorBinding(FunctionSymbol Function, bool Lifted);
    private readonly Dictionary<(SyntaxNode Site, string Path), OperatorBinding> operatorBindings = [];
    private readonly Dictionary<(SyntaxNode Site, string Path), TypeSymbol> predefinedBinaryBindings = [];
    private sealed record ConstraintOperatorBinding(ConstraintCallBinding Call, int Operand, bool Lifted);
    private readonly Dictionary<(SyntaxNode Site, string Path), ConstraintOperatorBinding> constraintOperatorBindings = [];

    private static string OperatorSourceName(SyntaxKind token, int arity, bool checkedOperator = false) => $"<operator:{token}:{arity}{(checkedOperator ? ":checked" : "")}>";

    private static bool SupportedOperator(SyntaxKind token, int arity) => arity == 1
        ? token is SyntaxKind.PlusToken or SyntaxKind.MinusToken or SyntaxKind.ExclamationToken or SyntaxKind.TildeToken or SyntaxKind.PlusPlusToken or SyntaxKind.MinusMinusToken or SyntaxKind.TrueKeyword or SyntaxKind.FalseKeyword
        : arity == 2 && token is SyntaxKind.PlusToken or SyntaxKind.MinusToken or SyntaxKind.AsteriskToken or
            SyntaxKind.SlashToken or SyntaxKind.PercentToken or SyntaxKind.AmpersandToken or SyntaxKind.BarToken or SyntaxKind.CaretToken or
            SyntaxKind.LessThanLessThanToken or SyntaxKind.GreaterThanGreaterThanToken or SyntaxKind.GreaterThanGreaterThanGreaterThanToken or
            SyntaxKind.EqualsEqualsToken or SyntaxKind.ExclamationEqualsToken or SyntaxKind.LessThanToken or SyntaxKind.LessThanEqualsToken or
            SyntaxKind.GreaterThanToken or SyntaxKind.GreaterThanEqualsToken;

    private void CollectOperators(NamedTypeSymbol owner, TypeDeclarationSyntax declaration)
    {
        if (!collectedOperators.Add(owner)) return;
        InTypeContext(owner, () =>
        {
            foreach (var syntax in TypeMembers(declaration).OfType<OperatorDeclarationSyntax>()) CollectOperator(owner, syntax);
            foreach (var syntax in TypeMembers(declaration).OfType<ConversionOperatorDeclarationSyntax>()) CollectConversion(owner, syntax);
        });
        CheckCheckedPairs(owner);
        foreach (var ((type, token, arity), group) in operators.Where(entry => entry.Key.Owner == owner))
        {
            var partner = token switch
            {
                SyntaxKind.TrueKeyword => SyntaxKind.FalseKeyword,
                SyntaxKind.FalseKeyword => SyntaxKind.TrueKeyword,
                SyntaxKind.EqualsEqualsToken => SyntaxKind.ExclamationEqualsToken,
                SyntaxKind.ExclamationEqualsToken => SyntaxKind.EqualsEqualsToken,
                SyntaxKind.LessThanToken => SyntaxKind.GreaterThanToken,
                SyntaxKind.GreaterThanToken => SyntaxKind.LessThanToken,
                SyntaxKind.LessThanEqualsToken => SyntaxKind.GreaterThanEqualsToken,
                SyntaxKind.GreaterThanEqualsToken => SyntaxKind.LessThanEqualsToken,
                _ => SyntaxKind.None
            };
            if (partner == SyntaxKind.None) continue;
            foreach (var symbol in group)
                if (operators.GetValueOrDefault((type, partner, arity))?.Any(other => other.ReturnType == symbol.ReturnType &&
                    other.Parameters.Select(p => (p.Type, p.Mode)).SequenceEqual(symbol.Parameters.Select(p => (p.Type, p.Mode)))) != true)
                    diagnostics.Report("SHP3064", $"运算符 {token} 需要参数及返回类型匹配的 {partner} 配对声明。", symbol.Location);
        }
    }

    private void CollectOperator(NamedTypeSymbol owner, OperatorDeclarationSyntax syntax)
    {
        var token = syntax.OperatorToken.Kind();
        var arity = syntax.ParameterList.Parameters.Count;
        var isChecked = syntax.CheckedKeyword.IsKind(SyntaxKind.CheckedKeyword);
        if (!SupportedOperator(token, arity) || syntax.ExplicitInterfaceSpecifier is not null || syntax.ReturnType is RefTypeSyntax)
        {
            Unsupported(syntax, "当前用户运算符仅支持一元／二元形式；显式接口与引用返回另行定义");
            return;
        }
        if (isChecked && !(arity == 1 && token is SyntaxKind.MinusToken or SyntaxKind.PlusPlusToken or SyntaxKind.MinusMinusToken ||
            arity == 2 && token is SyntaxKind.PlusToken or SyntaxKind.MinusToken or SyntaxKind.AsteriskToken or SyntaxKind.SlashToken))
        {
            diagnostics.Report("SHP3064", "checked 声明仅适用于一元 -／++／-- 和二元 +／-／*／/。", syntax);
            return;
        }
        CheckModifiers(syntax.Modifiers, syntax, owner.IsInterface
            ? [SyntaxKind.PublicKeyword, SyntaxKind.StaticKeyword, SyntaxKind.AbstractKeyword]
            : [SyntaxKind.PublicKeyword, SyntaxKind.StaticKeyword]);
        var (_, noInlining) = BindMemberAttributes(syntax, isStatic: true);
        if (owner.IsInterface)
        {
            if (!syntax.Modifiers.Any(SyntaxKind.StaticKeyword) || !syntax.Modifiers.Any(SyntaxKind.AbstractKeyword) ||
                syntax.Body is not null || syntax.ExpressionBody is not null)
                diagnostics.Report("SHP3064", "接口运算符必须声明为无函数体的 static abstract。", syntax);
        }
        else if (owner.IsStatic || !syntax.Modifiers.Any(SyntaxKind.PublicKeyword) || !syntax.Modifiers.Any(SyntaxKind.StaticKeyword) ||
            syntax.Body is null && syntax.ExpressionBody is null)
            diagnostics.Report("SHP3064", "用户运算符需要非静态 class/struct 中的 public static 函数体。", syntax);
        if (owner.IsReadOnlyRecord && token is SyntaxKind.EqualsEqualsToken or SyntaxKind.ExclamationEqualsToken)
            diagnostics.Report("SHP1003", "位置记录的合成相等运算符不能由用户声明替换。", syntax);
        var result = BindType(syntax.ReturnType, allowVoid: false, owner.FullName);
        var parameters = new List<VariableSymbol>();
        foreach (var parameter in syntax.ParameterList.Parameters)
        {
            if (parameter.AttributeLists.Count != 0 || parameter.Default is not null || parameter.Type is null ||
                parameter.Modifiers.Count != 0 && !(parameter.Modifiers.Count == 1 && parameter.Modifiers[0].IsKind(SyntaxKind.InKeyword)))
                diagnostics.Report("SHP3064", "运算符参数只允许无默认值的按值／in 形式。", parameter);
            if (parameters.Any(p => p.Name == parameter.Identifier.ValueText))
                diagnostics.Report("SHP1003", "运算符参数名称重复。", parameter);
            var type = parameter.Type is null ? TypeSymbol.Int : BindType(parameter.Type, false, owner.FullName);
            var mode = parameter.Modifiers.Any(SyntaxKind.InKeyword) ? ParameterMode.In : ParameterMode.Value;
            if (type.IsBorrowedValue && mode != ParameterMode.Value)
                diagnostics.Report("SHP3013", "借用值参数按值重借用；in 视图／借用聚合句柄尚未开放。", parameter);
            parameters.Add(new(nextVariable++, parameter.Identifier.ValueText, type, SourceLocation.At(parameter), mode));
        }
        if (owner.GenericDefinition is null && !parameters.Any(p => p.Type == owner || owner.IsStruct && ConversionUnderlying(p.Type) == owner || owner.IsInterface &&
            ConversionUnderlying(p.Type) is TypeParameterSymbol self && InterfaceClosure(self.Interfaces).Any(contract => SameConstructorParameterType(contract, owner))))
            diagnostics.Report("SHP3064", "运算符至少一个参数须为声明类型，或具有该接口自身约束的类型参数。", syntax);
        if (token is SyntaxKind.PlusPlusToken or SyntaxKind.MinusMinusToken && arity == 1 && result != parameters[0].Type)
            diagnostics.Report("SHP3064", "增减运算符的返回类型须与输入类型相同。", syntax);
        if (token is SyntaxKind.TrueKeyword or SyntaxKind.FalseKeyword && result != TypeSymbol.Bool)
            diagnostics.Report("SHP3064", "true／false 运算符必须返回 bool。", syntax);
        var key = (owner, token, arity);
        if (!operators.TryGetValue(key, out var group)) operators.Add(key, group = []);
        if (owner.GenericDefinition is null && group.Any(existing => existing.IsCheckedOperator == isChecked && SameMethodSignature(existing, parameters, 0, [])))
        {
            diagnostics.Report("SHP1003", "运算符签名重复；返回类型及参数名称不能区分签名。", syntax);
            return;
        }
        var symbol = new FunctionSymbol(functions.Count, $"<operator:{token}:{arity}:{group.Count}>", owner.FullName,
            result, parameters, SourceLocation.At(syntax), true)
            { NoInlining = noInlining, SourceName = OperatorSourceName(token, arity, isChecked), IsCheckedOperator = isChecked };
        functions.Add(symbol.FullName, symbol);
        group.Add(symbol);
        methodGroups[Join(owner.FullName, symbol.SourceName)] = group.Where(member => member.IsCheckedOperator == isChecked).ToList();
        if (owner.IsInterface)
        {
            interfaceMethods.Add(symbol);
            BindBorrowContract(symbol, syntax);
        }
        else operatorDeclarations.Add((symbol, syntax));
        LinkTypeMember(symbol, owner);
    }

    private sealed partial class BodyBinder
    {
        private HirExpression? BindUserOperator(SyntaxKind token, IReadOnlyList<HirExpression> operands, SyntaxNode syntax,
            IReadOnlyList<ExpressionSyntax?>? sourceExpressions = null, string bindingPath = "")
        {
            var key = (syntax, bindingPath);
            if (operands.Count == 2 && frontend.predefinedBinaryBindings.ContainsKey(key)) return null;
            frontend.constraintOperatorBindings.TryGetValue(key, out var constrained);
            FunctionSymbol? rebound = null;
            var candidates = new List<FunctionSymbol>();
            var dispatchOperands = new Dictionary<FunctionSymbol, int>(ReferenceEqualityComparer.Instance);
            if (constrained is not null && ConversionUnderlying(operands[constrained.Operand].Type) is NamedTypeSymbol concrete)
            {
                rebound = frontend.ResolveConstraintImplementation(concrete, constrained.Call, ConstraintTypeContext(), syntax);
                if (rebound is null) return new HirConstant(0, TypeSymbol.Int, SourceLocation.At(syntax));
                candidates.Add(rebound);
            }
            else
            {
                foreach (var owner in operands.Select(operand => ConversionUnderlying(operand.Type)).OfType<NamedTypeSymbol>().Distinct())
                    candidates.AddRange(CheckedCandidates(frontend.operators.GetValueOrDefault((owner, token, operands.Count)) ?? [], IsChecked(syntax)));
                for (int index = 0; index < operands.Count; index++)
                {
                    if (ConversionUnderlying(operands[index].Type) is not TypeParameterSymbol parameter ||
                        frontend.ResolveConstraintMethod(parameter, OperatorSourceName(token, operands.Count), syntax, staticMember: true, checkedOperators: IsChecked(syntax)) is not { } target)
                        continue;
                    foreach (var candidate in frontend.constraintOverloads.GetValueOrDefault(target) ?? [target])
                        if (dispatchOperands.TryAdd(candidate, index)) candidates.Add(candidate);
                }
            }
            if (candidates.Count == 0) return null;
            var expressions = syntax switch
            {
                BinaryExpressionSyntax binary => new[] { binary.Left, binary.Right },
                AssignmentExpressionSyntax assignment => [assignment.Left, assignment.Right],
                PrefixUnaryExpressionSyntax unary => [unary.Operand],
                PostfixUnaryExpressionSyntax unary => [unary.Operand],
                _ => []
            };
            if (sourceExpressions is not null)
                expressions = sourceExpressions.Select((source, index) => source ?? expressions[index]).ToArray();
            var supplied = SyntaxFactory.SeparatedList(operands.Select((_, index) => SyntaxFactory.Argument(SyntaxFactory.IdentifierName("operand" + index))));
            var inputs = operands.Select((operand, index) => (operand, index)).ToDictionary(pair => pair.index, pair => pair.operand);
            var forms = candidates.SelectMany(candidate => UserOperatorForms(candidate, token)).ToArray();
            bool Applicable(UserOperatorCandidate candidate) => operands.Select((operand, index) =>
                IsNull(expressions[index]) && candidate.Signature.Parameters[index].Type is VariantTypeSymbol { IsNullable: true } ||
                HasConstructorArgumentConversion(operand.Type, candidate.Signature.Parameters[index].Type, expressions[index])).All(valid => valid);
            UserOperatorCandidate? selected;
            if (rebound is not null) selected = forms.SingleOrDefault(candidate => candidate.Lifted == constrained!.Lifted);
            else if (constrained is not null)
                selected = forms.SingleOrDefault(candidate => candidate.Lifted == constrained.Lifted &&
                    dispatchOperands.GetValueOrDefault(candidate.Function, -1) == constrained.Operand &&
                    frontend.constraintDeclarations.TryGetValue(candidate.Function, out var contract) &&
                    ReferenceEquals(contract.GenericTemplate ?? contract, constrained.Call.Contract.GenericTemplate ?? constrained.Call.Contract) && Applicable(candidate));
            else if (frontend.operatorBindings.TryGetValue(key, out var original))
                selected = forms.SingleOrDefault(candidate => candidate.Lifted == original.Lifted &&
                    ReferenceEquals(candidate.Function.GenericTemplate ?? candidate.Function, original.Function.GenericTemplate ?? original.Function) && Applicable(candidate));
            else
            {
                var positions = Enumerable.Range(0, operands.Count).ToArray();
                var applicable = forms.Where(Applicable).ToArray();
                if (applicable.Length == 0) return null;
                var best = applicable.Where(candidate => applicable.All(other => ReferenceEquals(candidate, other) ||
                    Better(candidate, other))).ToArray();

                bool Better(UserOperatorCandidate first, UserOperatorCandidate second)
                {
                    if (first.Lifted != second.Lifted && first.Signature.Parameters.Zip(second.Signature.Parameters).All(pair => pair.First.Type == pair.Second.Type))
                        return !first.Lifted;
                    return BetterConstructor(new(first.Signature, positions), new(second.Signature, positions), supplied, inputs, []);
                }
                if (best.Length != 1)
                {
                    diagnostics.Report(best.Length == 0 && applicable.Length == 0 ? "SHP1004" : "SHP3063",
                        "用户运算符需要唯一的适用重载。", syntax);
                    return new HirConstant(0, TypeSymbol.Int, SourceLocation.At(syntax));
                }
                selected = best[0];
            }
            if (selected is null)
            {
                diagnostics.Report("SHP1004", "没有匹配已检查签名的用户运算符。", syntax);
                return new HirConstant(0, TypeSymbol.Int, SourceLocation.At(syntax));
            }
            if (frontend.IsOpenFunction(function))
            {
                if (frontend.constraintDeclarations.TryGetValue(selected.Function, out var contract))
                    frontend.constraintOperatorBindings.TryAdd(key, new(new(contract, ConstraintTypeContext()), dispatchOperands[selected.Function], selected.Lifted));
                else if (constrained is null) frontend.operatorBindings.TryAdd(key, new(selected.Function, selected.Lifted));
            }
            if (selected.Lifted) return BindLiftedUserOperator(selected.Function, token, operands, expressions, bindingPath);
            var arguments = operands.Select((operand, index) =>
            {
                var parameter = selected.Function.Parameters[index];
                var value = IsNull(expressions[index]) ? BindNull(parameter.Type, expressions[index]) : ConvertExpression(operand, expressions[index], parameter.Type, bindingPath + "/operand/" + index);
                RequireType(value, parameter.Type, expressions[index]);
                return parameter.Mode == ParameterMode.In
                    ? (HirExpression)new HirBorrowArgument(value, ParameterMode.In, value.Location) : value;
            }).ToArray();
            return new HirCall(selected.Function, arguments, SourceLocation.At(syntax));
        }
    }
}

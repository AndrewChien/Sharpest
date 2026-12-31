using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private readonly HashSet<NamedTypeSymbol> collectedOperators = [];
    private readonly Dictionary<(NamedTypeSymbol Owner, SyntaxKind Token, int Arity), List<FunctionSymbol>> operators = [];
    private readonly List<(FunctionSymbol Symbol, OperatorDeclarationSyntax Syntax)> operatorDeclarations = [];
    private readonly Dictionary<(SyntaxNode Site, string Path), FunctionSymbol> operatorBindings = [];

    private static bool SupportedOperator(SyntaxKind token, int arity) => arity == 1
        ? token is SyntaxKind.PlusToken or SyntaxKind.MinusToken or SyntaxKind.ExclamationToken or SyntaxKind.TildeToken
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
            foreach (var syntax in declaration.Members.OfType<OperatorDeclarationSyntax>()) CollectOperator(owner, syntax);
        });
        foreach (var ((type, token, arity), group) in operators.Where(entry => entry.Key.Owner == owner))
        {
            var partner = token switch
            {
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
        if (owner.IsInterface || !SupportedOperator(token, arity) || !syntax.CheckedKeyword.IsKind(SyntaxKind.None) ||
            syntax.ExplicitInterfaceSpecifier is not null || syntax.ReturnType is RefTypeSyntax)
        {
            Unsupported(syntax, "当前用户运算符仅支持普通一元／二元形式；接口、checked、转换、true/false、++/--及引用返回另行定义");
            return;
        }
        CheckModifiers(syntax.Modifiers, syntax, SyntaxKind.PublicKeyword, SyntaxKind.StaticKeyword);
        var (_, noInlining) = BindMemberAttributes(syntax, isStatic: true);
        if (owner.IsStatic || !syntax.Modifiers.Any(SyntaxKind.PublicKeyword) || !syntax.Modifiers.Any(SyntaxKind.StaticKeyword) ||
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
        if (!parameters.Any(p => p.Type == owner))
            diagnostics.Report("SHP3064", "运算符至少一个参数必须为声明它的 class/struct 类型。", syntax);
        var key = (owner, token, arity);
        if (!operators.TryGetValue(key, out var group)) operators.Add(key, group = []);
        if (owner.GenericDefinition is null && group.Any(existing => SameMethodSignature(existing, parameters, 0, [])))
        {
            diagnostics.Report("SHP1003", "运算符签名重复；返回类型及参数名称不能区分签名。", syntax);
            return;
        }
        var symbol = new FunctionSymbol(functions.Count, $"<operator:{token}:{arity}:{group.Count}>", owner.FullName,
            result, parameters, SourceLocation.At(syntax), true) { NoInlining = noInlining };
        functions.Add(symbol.FullName, symbol);
        group.Add(symbol);
        operatorDeclarations.Add((symbol, syntax));
        LinkTypeMember(symbol, owner);
    }

    private sealed partial class BodyBinder
    {
        private HirExpression? BindUserOperator(SyntaxKind token, IReadOnlyList<HirExpression> operands, SyntaxNode syntax,
            IReadOnlyList<ExpressionSyntax?>? sourceExpressions = null, string bindingPath = "")
        {
            var owners = operands.Select(operand => operand.Type).OfType<NamedTypeSymbol>().Distinct().ToArray();
            var candidates = owners.SelectMany(owner => frontend.operators.GetValueOrDefault((owner, token, operands.Count)) ?? []).ToList();
            if (candidates.Count == 0) return null;
            if (syntax is AssignmentExpressionSyntax)
            {
                frontend.Unsupported(syntax, "用户运算符的复合赋值需要独立的位置及拥有更新协议，当前请显式赋值");
                return operands[0];
            }
            var expressions = syntax switch
            {
                BinaryExpressionSyntax binary => new[] { binary.Left, binary.Right },
                PrefixUnaryExpressionSyntax unary => [unary.Operand],
                _ => []
            };
            if (sourceExpressions is not null)
                for (int index = 0; index < expressions.Length; index++) expressions[index] = sourceExpressions[index] ?? expressions[index];
            var supplied = SyntaxFactory.SeparatedList(operands.Select((_, index) => SyntaxFactory.Argument(SyntaxFactory.IdentifierName("operand" + index))));
            var inputs = operands.Select((operand, index) => (operand, index)).ToDictionary(pair => pair.index, pair => pair.operand);
            FunctionSymbol? selected;
            if (frontend.operatorBindings.TryGetValue((syntax, bindingPath), out var original))
                selected = candidates.SingleOrDefault(candidate => ReferenceEquals(candidate.GenericTemplate ?? candidate, original.GenericTemplate ?? original) &&
                    operands.Select((operand, index) => HasConstructorArgumentConversion(operand.Type, candidate.Parameters[index].Type, expressions[index])).All(valid => valid));
            else
            {
                var positions = Enumerable.Range(0, operands.Count).ToArray();
                var applicable = candidates.Where(candidate => operands.Select((operand, index) =>
                    HasConstructorArgumentConversion(operand.Type, candidate.Parameters[index].Type, expressions[index])).All(valid => valid))
                    .Select(candidate => new OverloadCandidate(candidate, positions)).ToArray();
                var best = applicable.Where(candidate => applicable.All(other => ReferenceEquals(candidate, other) ||
                    BetterConstructor(candidate, other, supplied, inputs, []))).ToArray();
                if (best.Length != 1)
                {
                    diagnostics.Report(best.Length == 0 && applicable.Length == 0 ? "SHP1004" : "SHP3063",
                        "用户运算符需要唯一的适用重载。", syntax);
                    return new HirConstant(0, TypeSymbol.Int, SourceLocation.At(syntax));
                }
                selected = best[0].Function;
            }
            if (selected is null)
            {
                diagnostics.Report("SHP1004", "没有匹配已检查签名的用户运算符。", syntax);
                return new HirConstant(0, TypeSymbol.Int, SourceLocation.At(syntax));
            }
            if (frontend.IsOpenFunction(function)) frontend.operatorBindings.TryAdd((syntax, bindingPath), selected);
            var arguments = operands.Select((operand, index) =>
            {
                var parameter = selected.Parameters[index];
                var value = ConvertExpression(operand, expressions[index], parameter.Type);
                RequireType(value, parameter.Type, expressions[index]);
                return parameter.Mode == ParameterMode.In
                    ? (HirExpression)new HirBorrowArgument(value, ParameterMode.In, value.Location) : value;
            }).ToArray();
            return new HirCall(selected, arguments, SourceLocation.At(syntax));
        }
    }
}

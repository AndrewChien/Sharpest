using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private EnumTypeSymbol? splitOptionsType;
    private bool hasSpanSplitRuntime;
    private readonly HashSet<MethodDeclarationSyntax> splitOptionGuards = new(ReferenceEqualityComparer.Instance);

    private HirFunction? BindSplitOptionsGuard(FunctionSymbol symbol, MethodDeclarationSyntax syntax)
    {
        if (!splitOptionGuards.Contains(syntax)) return null;
        var location = SourceLocation.At(syntax);
        var value = new HirVariable(symbol.Parameters[0], location);
        var unknown = new HirBinary(value, BinaryOperator.BitAnd, new HirConstant(~3, TypeSymbol.Int, location), TypeSymbol.Int, location);
        var invalid = new HirBinary(unknown, BinaryOperator.NotEqual, new HirConstant(0, TypeSymbol.Int, location), TypeSymbol.Bool, location);
        return new(symbol, new HirBlock([
            new HirExpressionStatement(new HirUnary(UnaryOperator.PanicIfTrue, invalid, TypeSymbol.Bool, location), location),
            new HirReturn(value, location)
        ], location));
    }

    private sealed partial class BodyBinder
    {
        private static bool IsSpanSplitReceiver(TypeSymbol type) => type is SpanTypeSymbol { ReadOnly: true } span && span.ElementType == TypeSymbol.Char;

        private HirExpression? BindSpanSplit(InvocationExpressionSyntax syntax, HirExpression? receiver)
        {
            if (receiver is null || !IsSpanSplitReceiver(receiver.Type) || CalledMember(syntax) is not { } member ||
                member.Identifier.ValueText is not ("Split" or "SplitAny")) return null;
            var supplied = syntax.ArgumentList.Arguments;
            var location = SourceLocation.At(syntax);
            if (!frontend.hasSpanSplitRuntime || member is not IdentifierNameSyntax || supplied.Count is not (2 or 3) ||
                supplied.Any(argument => !argument.RefKindKeyword.IsKind(SyntaxKind.None)))
                return Invalid("Split／SplitAny 需要可写 destination 范围视图、separator／separators 和可选 options；需要内建 Range／StringSplitOptions。");
            var any = member.Identifier.ValueText == "SplitAny";
            var destination = frontend.SpanOf(frontend.rangeValueType!, false);
            var characters = frontend.SpanOf(TypeSymbol.Char, true);
            var parameters = new[]
            {
                new VariableSymbol(-1, "destination", destination, location),
                new VariableSymbol(-1, any ? "separators" : "separator", characters, location),
                new VariableSymbol(-1, "options", frontend.splitOptionsType!, location)
            };
            var signature = new FunctionSymbol(-1, member.Identifier.ValueText, "<SpanSplit>", TypeSymbol.Int, parameters.Take(supplied.Count).ToArray(), location);
            if (!BindNamedArgumentOrder(signature, supplied, syntax, out var order, reportErrors: false))
                return Invalid("Split／SplitAny 的参数名、位置或数量不匹配。");
            order ??= Enumerable.Range(0, supplied.Count).ToArray();
            var arguments = new HirExpression[] { receiver, null!, null!, new HirConstant(0, TypeSymbol.Int, location) };
            var helper = any ? "Any" : "Element";
            for (var index = 0; index < supplied.Count; index++)
            {
                var position = order[index];
                var expression = supplied[index].Expression;
                HirExpression value;
                if (position == 1 && !any)
                {
                    if (WithoutParentheses(expression).IsKind(SyntaxKind.DefaultLiteralExpression) || WithoutParentheses(expression) is ImplicitObjectCreationExpressionSyntax)
                    {
                        diagnostics.Report("SHP3054", "Split 的无类型分隔符不能唯一选择 char 或字符序列；请显式标注类型。", expression);
                        return new HirConstant(0, TypeSymbol.Int, location);
                    }
                    value = BindExpressionCore(expression, HasCollectionBranch(expression) ? characters : null);
                    var type = value.Type is SequenceTypeSymbol ? (TypeSymbol)characters : TypeSymbol.Char;
                    value = ConvertExpression(value, expression, type);
                    RequireType(value, type, expression);
                    if (type == characters) helper = "Sequence";
                }
                else
                {
                    value = BindExpression(expression, parameters[position].Type);
                    RequireType(value, parameters[position].Type, expression);
                    if (position == 2) value = new HirUnary(UnaryOperator.Identity, value, TypeSymbol.Int, value.Location);
                }
                arguments[position + 1] = value;
            }
            return new HirCall(frontend.functions["Sharpest.CompilerRuntime.Text.SpanSplit." + helper], arguments, location)
            {
                ArgumentEvaluationOrder = new[] { 0 }.Concat(order.Select(index => index + 1))
                    .Concat(supplied.Count == 2 ? new[] { 3 } : []).ToArray()
            };

            HirExpression Invalid(string message)
            {
                diagnostics.Report("SHP3045", message, syntax);
                return new HirConstant(0, TypeSymbol.Int, location);
            }

            static bool HasCollectionBranch(ExpressionSyntax value) => WithoutParentheses(value) switch
            {
                CollectionExpressionSyntax => true,
                ConditionalExpressionSyntax choice => HasCollectionBranch(choice.WhenTrue) || HasCollectionBranch(choice.WhenFalse),
                SwitchExpressionSyntax choice => choice.Arms.Any(arm => HasCollectionBranch(arm.Expression)),
                _ => false
            };
        }
    }
}

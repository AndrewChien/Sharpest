using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private readonly HashSet<SyntaxNode> booleanLogicalBindings = [];

    private sealed partial class BodyBinder
    {
        private HirExpression? BindUserLogical(SyntaxKind token, HirExpression left, HirExpression right, SyntaxNode syntax)
        {
            if (frontend.booleanLogicalBindings.Contains(syntax)) return null;
            var and = token == SyntaxKind.AmpersandAmpersandToken;
            var operation = BindUserOperator(and ? SyntaxKind.AmpersandToken : SyntaxKind.BarToken,
                [left, right], syntax, bindingPath: "/logical/operator");
            if (operation is null) return null;
            if (operation is not HirCall call || call.Type is VariantTypeSymbol { IsNullable: true } || call.Function.ReturnType != call.Function.Parameters[0].Type ||
                call.Function.ReturnType != call.Function.Parameters[1].Type)
            {
                diagnostics.Report("SHP3064", "短路逻辑需要非提升的用户 &／|，其两个参数及结果类型须相同。", syntax);
                return operation;
            }
            var location = SourceLocation.At(syntax);
            var snapshot = new VariableSymbol(frontend.nextVariable++, "<logical>", call.Type, location);
            var value = new HirVariable(snapshot, location);
            var origin = ((BinaryExpressionSyntax)syntax).Left;
            var test = BindUserOperator(and ? SyntaxKind.FalseKeyword : SyntaxKind.TrueKeyword,
                [value], syntax, [origin], "/logical/test");
            if (test is null)
            {
                diagnostics.Report("SHP3064", "用户短路逻辑需要匹配的 true／false 声明。", syntax);
                return operation;
            }
            RequireType(test, TypeSymbol.Bool, syntax);
            var input = call.Arguments[0] is HirBorrowArgument borrowed ? borrowed.Value : call.Arguments[0];
            var argument = call.Function.Parameters[0].Mode == ParameterMode.In
                ? (HirExpression)new HirBorrowArgument(value, ParameterMode.In, location) : value;
            var combine = new HirCall(call.Function, [argument, call.Arguments[1]], location);
            return new HirLiftedOperation([new(snapshot, input, location)],
                new HirConditional(test, value, combine, location), location);
        }
    }
}

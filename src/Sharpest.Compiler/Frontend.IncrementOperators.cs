using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private sealed partial class BodyBinder
    {
        private HirExpression? BindUserIncrement(HirExpression target, int delta, bool postfix, ExpressionSyntax syntax)
        {
            var location = SourceLocation.At(syntax);
            var previous = new VariableSymbol(frontend.nextVariable++, "<previous>", target.Type, location);
            var value = BindUserOperator(delta > 0 ? SyntaxKind.PlusPlusToken : SyntaxKind.MinusMinusToken,
                [new HirVariable(previous, location)], syntax);
            if (value is null) return null;
            value = ConvertExpression(value, syntax, target.Type, "/result");
            RequireType(value, target.Type, syntax);
            return new HirAssign(target, value, location) { Previous = previous, IsPostfix = postfix };
        }
    }
}

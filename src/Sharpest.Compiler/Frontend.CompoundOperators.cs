using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private sealed partial class BodyBinder
    {
        private HirExpression? BindUserCompound(HirExpression target, SyntaxKind token, HirExpression right,
            AssignmentExpressionSyntax syntax)
        {
            var location = SourceLocation.At(syntax);
            var previous = new VariableSymbol(frontend.nextVariable++, "<previous>", target.Type, location);
            var value = BindUserOperator(token, [new HirVariable(previous, location), right], syntax);
            if (value is null) return null;
            // The assignment expression supplies no constant value for narrowing.
            value = ConvertExpression(value, syntax, target.Type, "/result");
            RequireType(value, target.Type, syntax);
            return new HirAssign(target, value, location) { Previous = previous };
        }
    }
}

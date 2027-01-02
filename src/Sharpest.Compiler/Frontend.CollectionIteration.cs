using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private static bool IsCollectionIterationType(TypeSymbol type) =>
        type is IteratorTypeSymbol || IsPatternIterationType(type);

    private sealed partial class BodyBinder
    {
        private HirStatement BindCollectionIteration(SyntaxNode site, ExpressionSyntax expression, HirExpression source,
            HirExpression target, Func<HirExpression, HirStatement> bindCurrent, bool preservePattern)
        {
            if (preservePattern || source.Type is not IteratorTypeSymbol iterator)
                return BindPatternIteration(site, expression, source, bindCurrent);
            var location = SourceLocation.At(site);
            var input = new VariableSymbol(frontend.nextVariable++, "<consumed-source>", iterator, location);
            var item = new VariableSymbol(frontend.nextVariable++, "<consumed-item>", iterator.ElementType, location);
            var receiver = new HirVariable(input, location);
            // The remaining length is exact even if a valid iterator has already
            // advanced. Reserve once before transferring any remaining item.
            var capacity = new HirBinary(new HirArrayLength(target, location), BinaryOperator.Add,
                new HirArrayLength(receiver, location), TypeSymbol.Int, location) { IsChecked = true };
            return new HirBlock([
                new HirDeclare(input, source, location),
                new HirExpressionStatement(new HirListEnsureCapacity(target, capacity, location), location),
                new HirForEach(item, receiver, bindCurrent(new HirVariable(item, location)), location)
            ], location);
        }
    }
}

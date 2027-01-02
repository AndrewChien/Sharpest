using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private readonly HashSet<MethodDeclarationSyntax> fileGuards = new(ReferenceEqualityComparer.Instance);

    private HirFunction? BindFileGuard(FunctionSymbol symbol, MethodDeclarationSyntax syntax)
    {
        if (!fileGuards.Contains(syntax)) return null;
        var location = SourceLocation.At(syntax);
        var invalid = new HirVariable(symbol.Parameters[0], location);
        var guard = new HirExpressionStatement(new HirUnary(UnaryOperator.PanicIfTrue, invalid, TypeSymbol.Bool, location), location);
        return new(symbol, new HirBlock([guard, new HirReturn(null, location)], location));
    }
}

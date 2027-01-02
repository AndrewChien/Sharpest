using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    // Syntax identity prevents a user-supplied path or same-named type from gaining intrinsic bodies.
    private readonly HashSet<MethodDeclarationSyntax> bitCastDeclarations = new(ReferenceEqualityComparer.Instance);

    private HirFunction? BindBitCastBody(FunctionSymbol symbol, MethodDeclarationSyntax syntax)
    {
        if (!bitCastDeclarations.Contains(syntax)) return null;
        var location = SourceLocation.At(syntax);
        var value = new HirVariable(symbol.Parameters[0], location);
        var conversion = new HirUnary(UnaryOperator.BitCast, value, symbol.ReturnType, location);
        return new(symbol, new HirBlock([new HirReturn(conversion, location)], location));
    }
}

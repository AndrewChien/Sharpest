using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    // As with other runtime intrinsics, syntax identity prevents source/path impersonation.
    private readonly HashSet<MethodDeclarationSyntax> consoleWriteDeclarations = new(ReferenceEqualityComparer.Instance);

    private HirFunction? BindConsoleWriteBody(FunctionSymbol symbol, MethodDeclarationSyntax syntax)
    {
        if (!consoleWriteDeclarations.Contains(syntax)) return null;
        var location = SourceLocation.At(syntax);
        var output = new HirConsoleWrite(new HirVariable(symbol.Parameters[0], location), location);
        return new(symbol, new HirBlock([new HirExpressionStatement(output, location)], location));
    }
}

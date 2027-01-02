using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    // As with other runtime intrinsics, syntax identity prevents source/path impersonation.
    private readonly HashSet<MethodDeclarationSyntax> consoleWriteDeclarations = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<MethodDeclarationSyntax> consoleReadDeclarations = new(ReferenceEqualityComparer.Instance);

    private HirFunction? BindConsoleWriteBody(FunctionSymbol symbol, MethodDeclarationSyntax syntax)
    {
        if (consoleReadDeclarations.Contains(syntax))
        {
            var site = SourceLocation.At(syntax);
            return new(symbol, new HirBlock([new HirReturn(new HirConsoleReadLine(symbol.ReturnType, site), site)], site));
        }
        if (!consoleWriteDeclarations.Contains(syntax)) return null;
        var location = SourceLocation.At(syntax);
        var value = new HirVariable(symbol.Parameters[^1], location);
        HirExpression? isError = symbol.Receiver is { } receiver
            ? new HirField(new HirVariable(receiver, location), ((NamedTypeSymbol)receiver.Type).Fields.Single(field => field.Name == "isError"), location)
            : null;
        var output = new HirConsoleWrite(value, location, isError);
        return new(symbol, new HirBlock([new HirExpressionStatement(output, location)], location));
    }
}

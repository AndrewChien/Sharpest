using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private readonly HashSet<MethodDeclarationSyntax> bitOperationsDeclarations = new(ReferenceEqualityComparer.Instance);

    private HirFunction? BindBitOperationsBody(FunctionSymbol symbol, MethodDeclarationSyntax syntax)
    {
        if (!bitOperationsDeclarations.Contains(syntax)) return null;
        var location = SourceLocation.At(syntax);
        var value = new HirVariable(symbol.Parameters[0], location);
        HirExpression body;
        if (IntegerBitOperations.CountOperation(syntax.Identifier.ValueText) is { } count)
            body = new HirUnary(count, value, symbol.ReturnType, location);
        else if (syntax.Identifier.ValueText is "RotateLeft" or "RotateRight")
            body = new HirBinary(value, syntax.Identifier.ValueText == "RotateLeft" ? BinaryOperator.RotateLeft : BinaryOperator.RotateRight,
                new HirVariable(symbol.Parameters[1], location), symbol.ReturnType, location);
        else return null;
        return new(symbol, new HirBlock([new HirReturn(body, location)], location));
    }
}

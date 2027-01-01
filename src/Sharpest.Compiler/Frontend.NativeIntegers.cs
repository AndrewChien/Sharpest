using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    // Native integers follow the current Windows x64 target, never the host process.
    private TypeSymbol? NativeIntegerType(ExpressionSyntax syntax)
    {
        if (syntax is IdentifierNameSyntax name)
        {
            if (name.Identifier.Text == "nint") return TypeSymbol.NInt;
            if (name.Identifier.Text == "nuint") return TypeSymbol.NUInt;
        }
        return BuiltinTypeName(syntax, "System") is IdentifierNameSyntax framework ? framework.Identifier.ValueText switch
        {
            "IntPtr" => TypeSymbol.NInt, "UIntPtr" => TypeSymbol.NUInt, _ => null
        } : null;
    }

    private sealed partial class BodyBinder
    {
        private HirExpression? NativeIntegerMember(MemberAccessExpressionSyntax syntax)
        {
            if (IsValueReceiver(syntax.Expression)) return null;
            var type = frontend.ResolveType(syntax.Expression.ToString(), function.Container, syntax.Expression)
                ?? frontend.NativeIntegerType(syntax.Expression);
            if (!IntegerTypes.IsNative(type)) return null;
            long? value = syntax.Name.Identifier.ValueText switch
            {
                "Size" => TargetLayout.Get(type!).Size,
                "MinValue" => IntegerTypes.Truncate(IntegerTypes.Minimum(type!), type!),
                "MaxValue" => IntegerTypes.Truncate(IntegerTypes.Maximum(type!), type!),
                _ => null
            };
            if (value is not { } number) return null;
            var resultType = syntax.Name.Identifier.ValueText == "Size" ? TypeSymbol.Int : type!;
            var location = SourceLocation.At(syntax);
            // Keep target-known properties distinct from language constants.
            return new HirUnary(UnaryOperator.Identity, new HirConstant(number, resultType, location), resultType, location);
        }
    }
}

namespace Sharpest.Compiler;

internal static class NativeAbi
{
    internal static bool IsScalar(TypeSymbol type) => NumericTypes.IsNumeric(IntegerTypes.Storage(type));

    internal static bool IsStorage(TypeSymbol type) => IsScalar(type) || type is NamedTypeSymbol { HasSequentialNativeLayout: true };
}

namespace Sharpest.Compiler;

internal static class NativeAbi
{
    internal static bool IsScalar(TypeSymbol type) => NumericTypes.IsNumeric(IntegerTypes.Storage(type));
}

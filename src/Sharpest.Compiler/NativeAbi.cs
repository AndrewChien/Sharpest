namespace Sharpest.Compiler;

internal static class NativeAbi
{
    internal static bool IsScalar(TypeSymbol type) => NumericTypes.IsNumeric(IntegerTypes.Storage(type));

    internal static bool IsStruct(TypeSymbol type) => type is NamedTypeSymbol { HasSequentialNativeLayout: true };

    internal static bool IsStorage(TypeSymbol type) => IsScalar(type) || IsStruct(type);

    internal static bool IsIndirectValue(TypeSymbol type) => IsStruct(type) && TargetLayout.Get(type).Size is not (1 or 2 or 4 or 8);

    internal static TypeSymbol RegisterType(TypeSymbol type) => !IsStruct(type) ? type : TargetLayout.Get(type).Size switch
    {
        1 => TypeSymbol.Byte, 2 => TypeSymbol.UShort, 4 => TypeSymbol.UInt, 8 => TypeSymbol.ULong,
        _ => throw new InvalidOperationException("结构不能使用单个寄存器载体。")
    };

    internal static bool HasValueStructs(FunctionSymbol function) => IsStruct(function.ReturnType) ||
        function.Parameters.Any(parameter => parameter.Mode == ParameterMode.Value && IsStruct(parameter.Type));

    internal static bool ContainsChar(TypeSymbol type) => type == TypeSymbol.Char ||
        type is NamedTypeSymbol { HasSequentialNativeLayout: true } named && named.Fields.Any(field => ContainsChar(field.Type));
}

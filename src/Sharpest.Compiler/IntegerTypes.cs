using Microsoft.CodeAnalysis.CSharp;

namespace Sharpest.Compiler;

internal static class IntegerTypes
{
    public static TypeSymbol? FromKeyword(SyntaxKind keyword) => keyword switch
    {
        SyntaxKind.IntKeyword => TypeSymbol.Int, SyntaxKind.ByteKeyword => TypeSymbol.Byte,
        SyntaxKind.SByteKeyword => TypeSymbol.SByte, SyntaxKind.ShortKeyword => TypeSymbol.Short,
        SyntaxKind.UShortKeyword => TypeSymbol.UShort, SyntaxKind.CharKeyword => TypeSymbol.Char,
        _ => null
    };

    public static bool IsInteger(TypeSymbol? type) => type == TypeSymbol.Int || IsNarrow(type);
    public static bool IsNarrow(TypeSymbol? type) => type == TypeSymbol.Byte || type == TypeSymbol.SByte ||
        type == TypeSymbol.Short || type == TypeSymbol.UShort || type == TypeSymbol.Char;
    public static bool IsSigned(TypeSymbol type) => type == TypeSymbol.Int || type == TypeSymbol.SByte || type == TypeSymbol.Short;
    public static int Minimum(TypeSymbol type) => type == TypeSymbol.SByte ? sbyte.MinValue
        : type == TypeSymbol.Short ? short.MinValue : type == TypeSymbol.Byte || type == TypeSymbol.UShort || type == TypeSymbol.Char ? 0 : int.MinValue;
    public static int Maximum(TypeSymbol type) => type == TypeSymbol.SByte ? sbyte.MaxValue
        : type == TypeSymbol.Short ? short.MaxValue : type == TypeSymbol.Byte ? byte.MaxValue
        : type == TypeSymbol.Char || type == TypeSymbol.UShort ? ushort.MaxValue : int.MaxValue;
    public static bool Fits(long value, TypeSymbol type) => value >= Minimum(type) && value <= Maximum(type);

    public static bool Implicit(TypeSymbol source, TypeSymbol target) => source == target && IsInteger(source) ||
        IsNarrow(source) && target == TypeSymbol.Int ||
        source == TypeSymbol.SByte && target == TypeSymbol.Short ||
        source == TypeSymbol.Byte && (target == TypeSymbol.Short || target == TypeSymbol.UShort) ||
        source == TypeSymbol.Char && target == TypeSymbol.UShort;

    public static bool ConstantConversion(HirConstant constant, TypeSymbol target) =>
        Implicit(constant.Type, target) || constant.Type == TypeSymbol.Int &&
        IsNarrow(target) && target != TypeSymbol.Char && Fits(constant.Value, target);

    public static int Truncate(int value, TypeSymbol type) => type == TypeSymbol.SByte ? unchecked((sbyte)value)
        : type == TypeSymbol.Short ? unchecked((short)value) : type == TypeSymbol.Byte ? unchecked((byte)value)
        : type == TypeSymbol.Char || type == TypeSymbol.UShort ? unchecked((ushort)value) : value;

    public static UnaryOperator Widen(TypeSymbol type) => type == TypeSymbol.Byte ? UnaryOperator.WidenByte
        : type == TypeSymbol.SByte ? UnaryOperator.WidenSByte : type == TypeSymbol.Short ? UnaryOperator.WidenShort
        : type == TypeSymbol.UShort ? UnaryOperator.WidenUShort : UnaryOperator.WidenChar;
    public static UnaryOperator Narrow(TypeSymbol type) => type == TypeSymbol.Byte ? UnaryOperator.NarrowByte
        : type == TypeSymbol.SByte ? UnaryOperator.NarrowSByte : type == TypeSymbol.Short ? UnaryOperator.NarrowShort
        : type == TypeSymbol.UShort ? UnaryOperator.NarrowUShort : UnaryOperator.NarrowChar;
}

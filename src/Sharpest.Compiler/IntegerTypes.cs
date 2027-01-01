using Microsoft.CodeAnalysis.CSharp;

namespace Sharpest.Compiler;

internal static class IntegerTypes
{
    public static TypeSymbol? FromKeyword(SyntaxKind keyword) => keyword switch
    {
        SyntaxKind.ULongKeyword => TypeSymbol.ULong, SyntaxKind.LongKeyword => TypeSymbol.Long, SyntaxKind.IntKeyword => TypeSymbol.Int, SyntaxKind.UIntKeyword => TypeSymbol.UInt, SyntaxKind.ByteKeyword => TypeSymbol.Byte,
        SyntaxKind.SByteKeyword => TypeSymbol.SByte, SyntaxKind.ShortKeyword => TypeSymbol.Short,
        SyntaxKind.UShortKeyword => TypeSymbol.UShort, SyntaxKind.CharKeyword => TypeSymbol.Char,
        _ => null
    };

    public static bool IsNative(TypeSymbol? type) => type == TypeSymbol.NInt || type == TypeSymbol.NUInt;
    public static TypeSymbol ConstantType(TypeSymbol type) => type == TypeSymbol.NInt ? TypeSymbol.Int : type == TypeSymbol.NUInt ? TypeSymbol.UInt : type;
    public static bool IsInteger(TypeSymbol? type) => IsNative(type) || type == TypeSymbol.ULong || type == TypeSymbol.Long || type == TypeSymbol.Int || type == TypeSymbol.UInt || IsNarrow(type);
    public static bool IsNarrow(TypeSymbol? type) => type == TypeSymbol.Byte || type == TypeSymbol.SByte ||
        type == TypeSymbol.Short || type == TypeSymbol.UShort || type == TypeSymbol.Char;
    public static bool IsSigned(TypeSymbol type) => type == TypeSymbol.NInt || type == TypeSymbol.Long || type == TypeSymbol.Int || type == TypeSymbol.SByte || type == TypeSymbol.Short;
    public static Int128 Minimum(TypeSymbol type) => (type == TypeSymbol.ULong || type == TypeSymbol.NUInt) ? 0 : (type == TypeSymbol.Long || type == TypeSymbol.NInt) ? long.MinValue : type == TypeSymbol.SByte ? sbyte.MinValue
        : type == TypeSymbol.Short ? short.MinValue : type == TypeSymbol.UInt || type == TypeSymbol.Byte || type == TypeSymbol.UShort || type == TypeSymbol.Char ? 0 : int.MinValue;
    public static Int128 Maximum(TypeSymbol type) => (type == TypeSymbol.ULong || type == TypeSymbol.NUInt) ? ulong.MaxValue : (type == TypeSymbol.Long || type == TypeSymbol.NInt) ? long.MaxValue : type == TypeSymbol.SByte ? sbyte.MaxValue
        : type == TypeSymbol.Short ? short.MaxValue : type == TypeSymbol.Byte ? byte.MaxValue
        : type == TypeSymbol.Char || type == TypeSymbol.UShort ? ushort.MaxValue : type == TypeSymbol.UInt ? uint.MaxValue : int.MaxValue;
    public static bool Fits(Int128 value, TypeSymbol type) => value >= Minimum(type) && value <= Maximum(type);

    public static bool Implicit(TypeSymbol source, TypeSymbol target) => source == target && IsInteger(source) ||
        target == TypeSymbol.Long && IsInteger(source) && source != TypeSymbol.ULong && source != TypeSymbol.NUInt ||
        target == TypeSymbol.ULong && (source == TypeSymbol.NUInt || source == TypeSymbol.UInt || source == TypeSymbol.Byte || source == TypeSymbol.UShort || source == TypeSymbol.Char) ||
        target == TypeSymbol.NInt && (source == TypeSymbol.Int || IsNarrow(source)) ||
        target == TypeSymbol.NUInt && (source == TypeSymbol.UInt || source == TypeSymbol.Byte || source == TypeSymbol.UShort || source == TypeSymbol.Char) ||
        IsNarrow(source) && target == TypeSymbol.Int ||
        target == TypeSymbol.UInt && (source == TypeSymbol.Byte || source == TypeSymbol.UShort || source == TypeSymbol.Char) ||
        source == TypeSymbol.SByte && target == TypeSymbol.Short ||
        source == TypeSymbol.Byte && (target == TypeSymbol.Short || target == TypeSymbol.UShort) ||
        source == TypeSymbol.Char && target == TypeSymbol.UShort;

    public static bool ConstantConversion(HirConstant constant, TypeSymbol target) =>
        Implicit(constant.Type, target) || constant.Type == TypeSymbol.Int &&
        (IsNarrow(target) && target != TypeSymbol.Char || target == TypeSymbol.UInt || target == TypeSymbol.ULong || target == TypeSymbol.NUInt) && Fits(constant.Value, target) ||
        constant.Type == TypeSymbol.Long && target == TypeSymbol.ULong && constant.Value >= 0;

    public static TypeSymbol Storage(TypeSymbol type) => type is EnumTypeSymbol enumeration ? enumeration.UnderlyingType : type;
    public static bool IsUInt(TypeSymbol type) => Storage(type) == TypeSymbol.UInt;
    public static bool IsUnsigned(TypeSymbol type) => IsUInt(type) || Storage(type) == TypeSymbol.ULong || Storage(type) == TypeSymbol.NUInt;
    public static bool Is64(TypeSymbol type) => IsNative(type) || Storage(type) == TypeSymbol.Long || Storage(type) == TypeSymbol.ULong;
    public static Int128 Value(long bits, TypeSymbol type) => Is64(type) && IsUnsigned(type) ? unchecked((ulong)bits)
        : IsUInt(type) ? unchecked((uint)bits) : bits;

    public static TypeSymbol? BinaryType(TypeSymbol left, TypeSymbol right, HirConstant? leftConstant = null, HirConstant? rightConstant = null)
    {
        if (!IsInteger(left) || !IsInteger(right)) return null;
        if (left == TypeSymbol.ULong || right == TypeSymbol.ULong)
        {
            bool FitsULong(TypeSymbol type, HirConstant? constant) => Implicit(type, TypeSymbol.ULong) ||
                constant is not null && ConstantConversion(constant, TypeSymbol.ULong);
            return FitsULong(left, leftConstant) && FitsULong(right, rightConstant) ? TypeSymbol.ULong : null;
        }
        if (left == TypeSymbol.Long || right == TypeSymbol.Long)
        {
            if (left != TypeSymbol.NUInt && right != TypeSymbol.NUInt) return TypeSymbol.Long;
            var constant = left == TypeSymbol.Long ? leftConstant : rightConstant;
            return constant is not null && ConstantConversion(constant, TypeSymbol.ULong) ? TypeSymbol.ULong : null;
        }
        if (left == TypeSymbol.NUInt || right == TypeSymbol.NUInt)
        {
            bool FitsNativeUnsigned(TypeSymbol type, HirConstant? constant) => Implicit(type, TypeSymbol.NUInt) ||
                constant is not null && ConstantConversion(constant, TypeSymbol.NUInt);
            return FitsNativeUnsigned(left, leftConstant) && FitsNativeUnsigned(right, rightConstant) ? TypeSymbol.NUInt : null;
        }
        if (left == TypeSymbol.NInt || right == TypeSymbol.NInt)
            return left == TypeSymbol.UInt || right == TypeSymbol.UInt ? TypeSymbol.Long : TypeSymbol.NInt;
        if (left != TypeSymbol.UInt && right != TypeSymbol.UInt) return TypeSymbol.Int;
        bool FitsUInt(TypeSymbol type, HirConstant? constant) => type == TypeSymbol.UInt || Implicit(type, TypeSymbol.UInt) ||
            constant is not null && ConstantConversion(constant, TypeSymbol.UInt);
        return FitsUInt(left, leftConstant) && FitsUInt(right, rightConstant) ? TypeSymbol.UInt : TypeSymbol.Long;
    }

    public static long Truncate(Int128 value, TypeSymbol type) => type == TypeSymbol.SByte ? unchecked((sbyte)value)
        : type == TypeSymbol.Short ? unchecked((short)value) : type == TypeSymbol.Byte ? unchecked((byte)value)
        : type == TypeSymbol.Char || type == TypeSymbol.UShort ? unchecked((ushort)value) : type == TypeSymbol.Int || type == TypeSymbol.UInt ? unchecked((int)value) : unchecked((long)value);

    public static UnaryOperator Widen(TypeSymbol type) => type == TypeSymbol.Byte ? UnaryOperator.WidenByte
        : type == TypeSymbol.SByte ? UnaryOperator.WidenSByte : type == TypeSymbol.Short ? UnaryOperator.WidenShort
        : type == TypeSymbol.UShort ? UnaryOperator.WidenUShort : UnaryOperator.WidenChar;
    public static UnaryOperator Narrow(TypeSymbol type) => type == TypeSymbol.Byte ? UnaryOperator.NarrowByte
        : type == TypeSymbol.SByte ? UnaryOperator.NarrowSByte : type == TypeSymbol.Short ? UnaryOperator.NarrowShort
        : type == TypeSymbol.UShort ? UnaryOperator.NarrowUShort : UnaryOperator.NarrowChar;
}

using Microsoft.CodeAnalysis.CSharp;

namespace Sharpest.Compiler;

internal static class NumericTypes
{
    public static bool IsFloating(TypeSymbol? type) => type == TypeSymbol.Float || type == TypeSymbol.Double;
    public static bool IsNumeric(TypeSymbol? type) => IsFloating(type) || IntegerTypes.IsInteger(type);
    public static TypeSymbol? FromKeyword(SyntaxKind kind) => kind == SyntaxKind.FloatKeyword ? TypeSymbol.Float
        : kind == SyntaxKind.DoubleKeyword ? TypeSymbol.Double : IntegerTypes.FromKeyword(kind);
    public static bool Implicit(TypeSymbol source, TypeSymbol target) => IntegerTypes.Implicit(source, target) ||
        IsFloating(target) && (IntegerTypes.IsInteger(source) || source == target || source == TypeSymbol.Float && target == TypeSymbol.Double);
    public static bool ConstantConversion(HirConstant value, TypeSymbol target) => Implicit(value.Type, target) || IntegerTypes.ConstantConversion(value, target);
    public static TypeSymbol? BinaryType(TypeSymbol left, TypeSymbol right, HirConstant? a = null, HirConstant? b = null) =>
        !IsNumeric(left) || !IsNumeric(right) ? null : left == TypeSymbol.Double || right == TypeSymbol.Double ? TypeSymbol.Double
        : left == TypeSymbol.Float || right == TypeSymbol.Float ? TypeSymbol.Float : IntegerTypes.BinaryType(left, right, a, b);

    // Floating scalars share the existing constant/runtime bit container. No boxing is generated.
    public static long Encode(double value, TypeSymbol type) => type == TypeSymbol.Float
        ? unchecked((uint)BitConverter.SingleToInt32Bits((float)value)) : BitConverter.DoubleToInt64Bits(value);
    public static double Decode(long bits, TypeSymbol type) => type == TypeSymbol.Float
        ? BitConverter.Int32BitsToSingle(unchecked((int)bits)) : BitConverter.Int64BitsToDouble(bits);
    public static long One(TypeSymbol type) => IsFloating(type) ? Encode(1, type) : 1;
    public static long Negate(long bits, TypeSymbol type) => bits ^ (type == TypeSymbol.Float ? 0x80000000L : long.MinValue);

    public static long Convert(long bits, TypeSymbol source, TypeSymbol target, bool checkOverflow = false)
    {
        source = IntegerTypes.Storage(source);
        target = IntegerTypes.Storage(target);
        if (source == target) return bits;
        if (IsFloating(target))
        {
            if (IsFloating(source)) return Encode(Decode(bits, source), target);
            var integer = IntegerTypes.Value(bits, source);
            return target == TypeSymbol.Float ? Encode((float)integer, target) : Encode((double)integer, target);
        }
        if (!IsFloating(source)) return IntegerTypes.Truncate(IntegerTypes.Value(bits, source), target);
        var number = Math.Truncate(Decode(bits, source));
        var conversionType = !checkOverflow && IntegerTypes.IsNarrow(target) ? TypeSymbol.Int : target;
        var minimum = IntegerTypes.Minimum(conversionType);
        var maximum = IntegerTypes.Maximum(conversionType);
        if (checkOverflow && (!double.IsFinite(number) || number < (double)minimum || number >= (double)(maximum + 1)))
            throw new OverflowException("Floating-point conversion is outside the integer range.");
        Int128 result;
        if (double.IsNaN(number)) result = 0;
        else if (number < (double)minimum) result = minimum;
        else if (number >= (double)(maximum + 1)) result = maximum;
        else result = IntegerTypes.IsUnsigned(conversionType) ? (Int128)(ulong)number : (long)number;
        return IntegerTypes.Truncate(result, target);
    }

    public static long Evaluate(long left, BinaryOperator op, long right, TypeSymbol type)
    {
        var a = Decode(left, type);
        var b = Decode(right, type);
        bool? comparison = op switch
        {
            BinaryOperator.Equal => a == b, BinaryOperator.NotEqual => a != b,
            BinaryOperator.Less => a < b, BinaryOperator.LessOrEqual => a <= b,
            BinaryOperator.Greater => a > b, BinaryOperator.GreaterOrEqual => a >= b,
            _ => null
        };
        if (comparison is { } result) return result ? 1 : 0;
        if (type == TypeSymbol.Float)
        {
            float x = (float)a, y = (float)b;
            return Encode(op switch
            {
                BinaryOperator.Add => x + y, BinaryOperator.Subtract => x - y, BinaryOperator.Multiply => x * y,
                BinaryOperator.Divide => x / y, BinaryOperator.Remainder => x % y,
                _ => throw new InvalidOperationException("Unsupported floating-point operator.")
            }, type);
        }
        return Encode(op switch
        {
            BinaryOperator.Add => a + b, BinaryOperator.Subtract => a - b, BinaryOperator.Multiply => a * b,
            BinaryOperator.Divide => a / b, BinaryOperator.Remainder => a % b,
            _ => throw new InvalidOperationException("Unsupported floating-point operator.")
        }, type);
    }

    public static bool ValueEquals(long left, long right, TypeSymbol type) => IsFloating(type)
        ? Decode(left, type).Equals(Decode(right, type)) : left == right;

    public static int Hash(long bits, TypeSymbol type)
    {
        var number = Decode(bits, type);
        if (number == 0) return 0;
        if (double.IsNaN(number)) bits = type == TypeSymbol.Float ? 0x7fc00000L : 0x7ff8000000000000L;
        return type == TypeSymbol.Float ? unchecked((int)bits) : unchecked((int)bits) ^ (int)(bits >> 32);
    }

    public static long? Member(TypeSymbol type, string name)
    {
        if (!IsFloating(type)) return null;
        return name switch
        {
            "NaN" => Encode(double.NaN, type), "PositiveInfinity" => Encode(double.PositiveInfinity, type),
            "NegativeInfinity" => Encode(double.NegativeInfinity, type),
            "MaxValue" => Encode(type == TypeSymbol.Float ? float.MaxValue : double.MaxValue, type),
            "MinValue" => Encode(type == TypeSymbol.Float ? float.MinValue : double.MinValue, type),
            "Epsilon" => Encode(type == TypeSymbol.Float ? float.Epsilon : double.Epsilon, type), _ => null
        };
    }
}

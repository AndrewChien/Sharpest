using System.Buffers.Binary;

namespace Sharpest.Compiler;

internal static class StaticViewData
{
    public static HirStaticView? Create(SpanTypeSymbol type, IReadOnlyList<HirExpression> values, SourceLocation location)
    {
        if (!type.ReadOnly || values.Count == 0 || !HasLayout(type.ElementType) || !values.All(Constant)) return null;
        var size = TargetLayout.Get(type.ElementType).Size;
        var data = new byte[Math.Max(1, checked(size * values.Count))];
        for (var i = 0; i < values.Count; i++) Encode(values[i], data.AsSpan(i * size, size));
        return new(type, values, data, location);
    }

    private static bool HasLayout(TypeSymbol type) => type is EnumTypeSymbol ||
        NumericTypes.IsNumeric(type) || type == TypeSymbol.Bool ||
        type is NamedTypeSymbol { IsStruct: true, IsCopy: true, IsRefLike: false } named && named.Fields.All(field => HasLayout(field.Type));

    private static bool Constant(HirExpression value) => value switch
    {
        HirConstant or HirDefault => true,
        HirUnary { Operator: UnaryOperator.Identity } unary => Constant(unary.Operand),
        HirUnary unary => unary.Type is not NamedTypeSymbol &&
            CanEncode(unary.Operator) && Constant(unary.Operand),
        HirNewStruct { Constructor: null } aggregate => aggregate.Initializers.All(field => Constant(field.Value)),
        _ => false
    };

    // Admission must be explicit: an unhandled operation cannot reuse its operand's bits.
    private static bool CanEncode(UnaryOperator operation) => operation is
        UnaryOperator.Negate or UnaryOperator.Not or UnaryOperator.Complement or
        UnaryOperator.WidenByte or UnaryOperator.NarrowByte or UnaryOperator.WidenChar or UnaryOperator.NarrowChar or
        UnaryOperator.WidenSByte or UnaryOperator.NarrowSByte or UnaryOperator.WidenShort or UnaryOperator.NarrowShort or
        UnaryOperator.WidenUShort or UnaryOperator.NarrowUShort or UnaryOperator.ToInt32 or UnaryOperator.ToUInt32 or
        UnaryOperator.ToInt64 or UnaryOperator.ToUInt64 or UnaryOperator.FloatConvert or
        UnaryOperator.FloatIsNaN or UnaryOperator.FloatIsFinite or UnaryOperator.FloatIsInfinity;

    private static void Encode(HirExpression value, Span<byte> destination)
    {
        if (value is HirDefault) { destination.Clear(); return; }
        if (value is HirUnary { Operator: UnaryOperator.Identity } identity) { Encode(identity.Operand, destination); return; }
        if (value is HirNewStruct aggregate)
        {
            destination.Clear();
            var layout = TargetLayout.Get(aggregate.Type);
            foreach (var field in aggregate.Initializers)
                Encode(field.Value, destination.Slice(layout.Fields[field.Field.Index].Offset, TargetLayout.Get(field.Field.Type).Size));
            return;
        }
        var scalar = Scalar(value);
        switch (destination.Length)
        {
            case 1: destination[0] = unchecked((byte)scalar); break;
            case 2: BinaryPrimitives.WriteUInt16LittleEndian(destination, unchecked((ushort)scalar)); break;
            case 4: BinaryPrimitives.WriteInt32LittleEndian(destination, unchecked((int)scalar)); break;
            case 8: BinaryPrimitives.WriteInt64LittleEndian(destination, scalar); break;
        }
    }

    private static long Scalar(HirExpression value) => value switch
    {
        HirConstant constant => constant.Value,
        HirDefault => 0,
        HirUnary unary => unary.Operator switch
        {
            UnaryOperator.FloatConvert => NumericTypes.Convert(Scalar(unary.Operand), unary.Operand.Type, unary.Type, unary.IsChecked),
            UnaryOperator.FloatIsNaN => double.IsNaN(NumericTypes.Decode(Scalar(unary.Operand), unary.Operand.Type)) ? 1 : 0,
            UnaryOperator.FloatIsFinite => double.IsFinite(NumericTypes.Decode(Scalar(unary.Operand), unary.Operand.Type)) ? 1 : 0,
            UnaryOperator.FloatIsInfinity => double.IsInfinity(NumericTypes.Decode(Scalar(unary.Operand), unary.Operand.Type)) ? 1 : 0,
            UnaryOperator.Negate when NumericTypes.IsFloating(unary.Type) => NumericTypes.Negate(Scalar(unary.Operand), unary.Type),
            UnaryOperator.Negate => IntegerTypes.Truncate(unchecked(-Scalar(unary.Operand)), IntegerTypes.Storage(unary.Type)),
            UnaryOperator.Not => Scalar(unary.Operand) == 0 ? 1 : 0,
            UnaryOperator.Complement => ~Scalar(unary.Operand),
            UnaryOperator.NarrowByte => Scalar(unary.Operand) & 255,
            UnaryOperator.NarrowSByte => unchecked((sbyte)Scalar(unary.Operand)),
            UnaryOperator.NarrowShort => unchecked((short)Scalar(unary.Operand)),
            UnaryOperator.NarrowUShort => unchecked((ushort)Scalar(unary.Operand)),
            UnaryOperator.NarrowChar => Scalar(unary.Operand) & 65535,
            UnaryOperator.ToInt64 or UnaryOperator.ToUInt64 => IntegerTypes.Truncate(IntegerTypes.Value(Scalar(unary.Operand), unary.Operand.Type), IntegerTypes.Storage(unary.Type)),
            UnaryOperator.ToInt32 or UnaryOperator.ToUInt32 => unchecked((int)Scalar(unary.Operand)),
            UnaryOperator.Identity or UnaryOperator.WidenByte or UnaryOperator.WidenChar or
                UnaryOperator.WidenSByte or UnaryOperator.WidenShort or UnaryOperator.WidenUShort => Scalar(unary.Operand),
            _ => throw new InvalidOperationException("静态视图没有该一元操作的编码实现。")
        },
        _ => throw new InvalidOperationException("静态视图仅编码已验证的常量初始化项。")
    };
}

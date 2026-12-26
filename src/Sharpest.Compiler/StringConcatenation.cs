namespace Sharpest.Compiler;

internal static class StringConcatenation
{
    // A binary node carries the proof, so binding a long chain need not rescan it.
    internal static bool StableInput(HirExpression expression) => expression is
        HirStringLiteral or HirDefault { Type: StringTypeSymbol } or
        HirBinary { HasStableStringOperands: true } || StablePlace(expression);

    private static bool StablePlace(HirExpression expression) => expression switch
    {
        HirVariable => true,
        HirField field => StablePlace(field.Receiver),
        HirIndex index => StablePlace(index.Receiver) && Scalar(index.Index),
        _ => false
    };

    private static bool Scalar(HirExpression expression) => expression switch
    {
        HirConstant => true,
        HirVariable or HirField or HirIndex => StablePlace(expression),
        HirArrayLength length => StablePlace(length.Receiver),
        HirUnary unary => Scalar(unary.Operand),
        HirBinary binary => binary.Type.IsCopy && Scalar(binary.Left) && Scalar(binary.Right),
        _ => false
    };

    internal static IReadOnlyList<HirExpression>? Chain(HirBinary binary)
    {
        if (!binary.HasStableStringOperands ||
            binary.Left is not HirBinary { HasStableStringOperands: true } &&
            binary.Right is not HirBinary { HasStableStringOperands: true }) return null;
        var parts = new List<HirExpression>();
        Add(binary);
        return parts;

        void Add(HirExpression expression)
        {
            if (expression is HirBinary { HasStableStringOperands: true } concat)
            {
                Add(concat.Left);
                Add(concat.Right);
            }
            else parts.Add(expression);
        }
    }
}

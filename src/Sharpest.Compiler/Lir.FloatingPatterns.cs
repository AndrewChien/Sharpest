namespace Sharpest.Compiler;

internal sealed partial class Lowering
{
    private Operand LowerFloatingMembership(Operand input, IReadOnlyList<ScalarPatternRange> ranges, SourceLocation location)
    {
        var domain = FloatingPatterns.Domain(input.Type);
        Operand? union = null;
        foreach (var range in ranges)
        {
            if (range == domain) return Operand.Bool(true);
            Operand part;
            if (range.Min == domain.Max) part = IsNaN();
            else
            {
                var high = Int128.Min(range.Max, domain.Max - 1);
                part = range.Min == high ? Compare(BinaryOperator.Equal, high)
                    : range.Min == domain.Min ? Compare(BinaryOperator.LessOrEqual, high)
                    : high == domain.Max - 1 ? Compare(BinaryOperator.GreaterOrEqual, range.Min)
                    : Combine(Compare(BinaryOperator.GreaterOrEqual, range.Min), BinaryOperator.BitAnd,
                        Compare(BinaryOperator.LessOrEqual, high));
                if (range.Max == domain.Max) part = Combine(part, BinaryOperator.BitOr, IsNaN());
            }
            union = union is { } prior ? Combine(prior, BinaryOperator.BitOr, part) : part;
        }
        return union ?? Operand.Bool(false);

        Operand IsNaN()
        {
            var target = Temporary(TypeSymbol.Bool, location);
            current.Instructions.Add(new LirBinary(target, input, BinaryOperator.NotEqual, input, location));
            return Operand.From(target);
        }
        Operand Compare(BinaryOperator op, Int128 key)
        {
            var target = Temporary(TypeSymbol.Bool, location);
            current.Instructions.Add(new LirBinary(target, input, op,
                new Operand(input.Type, null, FloatingPatterns.Bits(key, input.Type)), location));
            return Operand.From(target);
        }
        Operand Combine(Operand left, BinaryOperator op, Operand right)
        {
            var target = Temporary(TypeSymbol.Bool, location);
            current.Instructions.Add(new LirBinary(target, left, op, right, location));
            return Operand.From(target);
        }
    }
}

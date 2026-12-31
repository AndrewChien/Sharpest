namespace Sharpest.Compiler;

// A null Source inserts this List's original contents without a temporary buffer.
public sealed record LirListInsertRange(Place List, Operand Index, Place? Source, SourceLocation Location) : LirInstruction(Location)
{
    public override Slot? Destination => null;
    public override IEnumerable<Operand> Inputs => [Index];
}

internal sealed partial class Lowering
{
    private Operand LowerListInsertRange(HirListInsertRange insert)
    {
        var target = LowerBorrowPlace(insert.Receiver);
        var reservation = $"insertRange{loan++}";
        current.Instructions.Add(new LirBorrowStart(reservation, target, insert.Location, ParameterMode.Ref, TwoPhase: true));
        Place? source = null;
        void LowerSource()
        {
            if (insert.Self) return;
            var viewType = new SpanTypeSymbol(((ListTypeSymbol)insert.Receiver.Type).ElementType, true);
            source = ViewPlace(LowerView(new HirView(viewType, insert.Source, null, null, insert.Source.Location)));
        }
        if (insert.SourceFirst) LowerSource();
        var index = LowerExpression(insert.Index);
        if (!insert.SourceFirst) LowerSource();
        current.Instructions.Add(new LirBorrowActivate(reservation, insert.Location));
        current.Instructions.Add(new LirListInsertRange(target with { ThroughLoan = reservation }, index, source, insert.Location));
        current.Instructions.Add(new LirBorrowEnd(reservation, insert.Location));
        return new(TypeSymbol.Void, null, 0);
    }
}

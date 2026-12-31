namespace Sharpest.Compiler;

// A null Source appends the original prefix of this same List after reserving.
public sealed record LirListAddRange(Place List, Place? Source, SourceLocation Location) : LirInstruction(Location)
{
    public override Slot? Destination => null;
    public override IEnumerable<Operand> Inputs => [];
}

internal sealed partial class Lowering
{
    private Operand LowerListAddRange(HirListAddRange add)
    {
        var target = LowerBorrowPlace(add.Receiver);
        var reservation = $"addRange{loan++}";
        current.Instructions.Add(new LirBorrowStart(reservation, target, add.Location, ParameterMode.Ref, TwoPhase: true));
        Place? source = null;
        if (!add.Self)
        {
            var viewType = new SpanTypeSymbol(((ListTypeSymbol)add.Receiver.Type).ElementType, true);
            source = ViewPlace(LowerView(new HirView(viewType, add.Source, null, null, add.Source.Location)));
        }
        current.Instructions.Add(new LirBorrowActivate(reservation, add.Location));
        current.Instructions.Add(new LirListAddRange(target with { ThroughLoan = reservation }, source, add.Location));
        current.Instructions.Add(new LirBorrowEnd(reservation, add.Location));
        return new(TypeSymbol.Void, null, 0);
    }
}

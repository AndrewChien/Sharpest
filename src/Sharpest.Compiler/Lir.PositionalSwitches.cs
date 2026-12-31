namespace Sharpest.Compiler;

internal sealed partial class Lowering
{
    private Operand LowerPositionalSwitch(HirSwitch selection, List<Place>? viewSources = null)
    {
        var location = selection.Location;
        var enclosingOwners = expressionOwners.ToArray();
        expressionOwners.Clear();
        scopes.Add([]);
        if (selection.Variable.Type.IsBorrowedValue) LowerPatternView(selection.Variable, selection.Input);
        else if (selection.PreservesCopyReceiver)
        {
            var source = LowerPlace(selection.Input);
            references.Add(selection.Variable.Id, source);
            _ = Load(source, location);
        }
        else
        {
            var snapshot = AddVariable(selection.Variable);
            current.Instructions.Add(new LirStorageLive(snapshot, location));
            Transfer(snapshot, LowerExpression(selection.Input), location);
        }
        EndExpression(location);
        var inputBlock = current.Id;
        var result = Temporary(selection.Type, location);
        expressionOwners.Remove(result);
        var join = NewBlock();
        foreach (var arm in selection.Arms)
        {
            current.SwitchInputBlock = inputBlock;
            scopes.Add([]);
            foreach (var local in arm.OutputLocals)
                current.Instructions.Add(new LirStorageLive(AddVariable(local), local.Location));
            var matched = NewBlock();
            var rejected = NewBlock();
            var next = NewBlock();
            LowerFullCondition(arm.Test!, matched, rejected);
            current = matched;
            if (arm.Guard is not null)
            {
                var accepted = NewBlock();
                LowerFullCondition(arm.Guard, accepted, rejected);
                current = accepted;
            }
            StoreSwitchResult(result, arm.Value, viewSources);
            EndExpression(location);
            EmitScopeExits(scopes.Count - 1, location);
            Goto(join, location);
            current = rejected;
            EndScope(location);
            Goto(next, location);
            current = next;
        }
        // Coverage has proved this edge impossible. Keep every test/call above.
        EmitScopeExits(0, location);
        current.Terminator = new LirUnreachable(location);
        current = join;
        EndScope(location);
        if (selection.PreservesCopyReceiver) references.Remove(selection.Variable.Id);
        expressionOwners.AddRange(enclosingOwners);
        if (result.OwnsValue) expressionOwners.Add(result);
        return Operand.From(result);
    }
}

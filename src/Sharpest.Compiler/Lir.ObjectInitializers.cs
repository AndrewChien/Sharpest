namespace Sharpest.Compiler;

internal sealed partial class Lowering
{
    private Operand LowerObjectInitialization(HirObjectInitialization initialization)
    {
        var location = initialization.Location;
        scopes.Add([]);
        var owner = AddVariable(initialization.Receiver);
        current.Instructions.Add(new LirStorageLive(owner, location));
        Transfer(owner, LowerExpression(initialization.Creation), location);
        foreach (var operation in initialization.Operations)
        {
            if (operation is HirAssign assignment) LowerAssignment(assignment, discard: true);
            else LowerExpression(operation);
        }
        var result = CopyToTemporary(Operand.From(owner), location);
        EndScope(location);
        return result;
    }
}

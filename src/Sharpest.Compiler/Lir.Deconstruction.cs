namespace Sharpest.Compiler;

internal sealed partial class Lowering
{
    private Operand LowerDeconstruction(HirDeconstruction deconstruction)
    {
        scopes.Add([]);
        foreach (var declaration in deconstruction.Locals)
        {
            var slot = AddVariable(declaration.Variable);
            current.Instructions.Add(new LirStorageLive(slot, declaration.Location));
            if (declaration.Initializer is not null)
                Transfer(slot, LowerExpression(declaration.Initializer), declaration.Location);
        }
        _ = LowerExpression(deconstruction.Call);
        var result = LowerExpression(deconstruction.Result);
        EndScope(deconstruction.Location);
        return result;
    }
}

namespace Sharpest.Compiler;

internal sealed partial class Lowering
{
    private Operand LowerObjectInitialization(HirObjectInitialization initialization)
    {
        var location = initialization.Location;
        // Statement operations end their own expressions, not enclosing owners.
        var enclosingOwners = expressionOwners.ToArray();
        expressionOwners.Clear();
        scopes.Add([]);
        var owner = AddVariable(initialization.Receiver);
        current.Instructions.Add(new LirStorageLive(owner, location));
        Transfer(owner, LowerExpression(initialization.Creation), location);
        foreach (var operation in initialization.Operations)
        {
            if (operation is HirExpressionStatement { Expression: HirAssign assignment }) LowerAssignment(assignment, discard: true);
            else if (operation is HirExpressionStatement expression) LowerExpression(expression.Expression);
            else LowerStatement(operation);
        }
        var result = CopyToTemporary(Operand.From(owner), location);
        EndScope(location);
        expressionOwners.InsertRange(0, enclosingOwners);
        return result;
    }
}

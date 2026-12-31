namespace Sharpest.Compiler;

internal sealed partial class Lowering
{
    private void LowerPatternCondition(HirPatternQuery query, LirBlock whenTrue, LirBlock whenFalse)
    {
        scopes.Add([]);
        var loans = new List<(int Variable, string Loan)>();
        foreach (var declaration in query.Locals)
        {
            if (declaration.Variable.Type.IsBorrowedValue)
                LowerPatternView(declaration.Variable, declaration.Initializer!);
            else if (declaration.Initializer is HirBorrowArgument borrowed)
            {
                var source = LowerBorrowPlace(borrowed.Value);
                var id = $"query{loan++}";
                current.Instructions.Add(new LirBorrowStart(id, source, declaration.Location, borrowed.Mode));
                references.Add(declaration.Variable.Id, source with { ThroughLoan = id });
                loans.Add((declaration.Variable.Id, id));
            }
            else
            {
                var slot = AddVariable(declaration.Variable);
                current.Instructions.Add(new LirStorageLive(slot, declaration.Location));
                if (declaration.Initializer is not null) Transfer(slot, LowerExpression(declaration.Initializer), declaration.Location);
            }
        }
        var matched = NewBlock();
        var rejected = NewBlock();
        LowerCondition(query.Test, matched, rejected);
        current = matched;
        foreach (var binding in query.Bindings)
            Transfer(variables[binding.Variable.Id], LowerExpression(binding.Value), binding.Variable.Location);
        Exit(whenTrue);
        current = rejected;
        Exit(whenFalse);
        foreach (var item in loans) references.Remove(item.Variable);
        scopes.RemoveAt(scopes.Count - 1);

        void Exit(LirBlock target)
        {
            EmitScopeExits(scopes.Count - 1, query.Location);
            foreach (var item in loans.AsEnumerable().Reverse())
                current.Instructions.Add(new LirBorrowEnd(item.Loan, query.Location));
            Goto(target, query.Location);
        }
    }

    private void LowerPatternView(VariableSymbol variable, HirExpression input)
    {
        var source = LowerView(input);
        var slot = AddVariable(variable);
        current.Instructions.Add(new LirStorageLive(slot, variable.Location));
        current.Instructions.Add(new LirViewCopy(slot, Operand.From(source.Value), variable.Location));
        views.Add(variable.Id, BorrowView(slot, ViewPlace(source), variable.Type, variable.Location));
    }
}

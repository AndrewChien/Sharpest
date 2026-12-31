namespace Sharpest.Compiler;

public sealed partial class Interpreter
{
    private RuntimeValue EvaluateTupleAssignment(HirTupleAssignment tuple, Frame frame, bool consume)
    {
        var targets = tuple.Targets.Select(t => t is null ? null : BorrowPlace(t, frame)).ToArray();
        frame.Scopes.Add([]);
        try
        {
            Save(tuple.Input);
            foreach (var value in tuple.Values) Save(value);
            for (var i = 0; i < targets.Length; i++)
                if (targets[i] is { } target)
                    Assign(target, Evaluate(new HirVariable(tuple.Values[i].Variable, tuple.Location), frame));
            return consume ? Evaluate(tuple.Result, frame) : new RuntimeValue(TypeSymbol.Void);
        }
        finally { EndScope(frame); }

        void Save(HirDeclare declaration)
        {
            var value = Evaluate(declaration.Initializer!, frame);
            frame.Scopes[^1].Add(declaration.Variable.Id);
            frame[declaration.Variable.Id] = value;
            Adopt(value);
        }
    }
}

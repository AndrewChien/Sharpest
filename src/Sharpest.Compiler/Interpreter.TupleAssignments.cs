namespace Sharpest.Compiler;

public sealed partial class Interpreter
{
    private RuntimeValue EvaluateTupleAssignment(HirTupleAssignment tuple, Frame frame, bool consume)
    {
        var targets = new RuntimePlace?[tuple.Targets.Count];
        frame.Scopes.Add([]);
        try
        {
            for (var i = 0; i < tuple.Targets.Count; i++)
            {
                if (tuple.Targets[i] is HirTuplePropertyTarget property)
                {
                    if (property.Receiver is { } receiver)
                    {
                        frame.Places.Add(receiver.Id, BorrowPlace(property.Target.Receiver!, frame));
                        frame.Borrowed.Add(receiver.Id);
                        frame.ReferenceLocals.Add(receiver.Id);
                        frame.Scopes[^1].Add(receiver.Id);
                    }
                    foreach (var position in property.Target.IndexEvaluationOrder ?? Enumerable.Range(0, property.Indices.Count).ToArray())
                        Save(property.Indices[position]);
                }
                else if (tuple.Targets[i] is { } target) targets[i] = BorrowPlace(target, frame);
            }
            Save(tuple.Input);
            foreach (var value in tuple.Values) Save(value);
            for (var i = 0; i < targets.Length; i++)
                if (tuple.Targets[i] is HirTuplePropertyTarget property) Invoke(property.Setter, frame);
                else if (targets[i] is { } target)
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

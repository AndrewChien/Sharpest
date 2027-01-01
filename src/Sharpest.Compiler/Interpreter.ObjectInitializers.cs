namespace Sharpest.Compiler;

public sealed partial class Interpreter
{
    private RuntimeValue EvaluateObjectInitialization(HirObjectInitialization initialization, Frame frame)
    {
        frame.Scopes.Add([]);
        try
        {
            var value = Evaluate(initialization.Creation, frame);
            Adopt(value);
            frame[initialization.Receiver.Id] = value;
            frame.Scopes[^1].Add(initialization.Receiver.Id);
            foreach (var operation in initialization.Operations)
                if (operation is HirAssign assignment) Assign(assignment, frame, discard: true);
                else Evaluate(operation, frame, consume: false);
            return Evaluate(new HirVariable(initialization.Receiver, initialization.Location), frame);
        }
        finally { EndScope(frame); }
    }
}

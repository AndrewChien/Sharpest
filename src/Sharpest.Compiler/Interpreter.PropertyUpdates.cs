namespace Sharpest.Compiler;

public sealed partial class Interpreter
{
    private RuntimeValue EvaluatePropertyUpdate(HirPropertyUpdate update, Frame frame)
    {
        frame.Scopes.Add([]);
        try
        {
            if (update.Receiver is { } receiver)
            {
                frame.Places.Add(receiver.Id, BorrowPlace(update.Target.Receiver!, frame));
                frame.Borrowed.Add(receiver.Id);
                frame.ReferenceLocals.Add(receiver.Id);
                frame.Scopes[^1].Add(receiver.Id);
            }
            if (update.Index is { } index)
            {
                frame[index.Id] = Evaluate(update.Target.Index!, frame);
                frame.Scopes[^1].Add(index.Id);
            }
            frame[update.Previous.Variable.Id] = Evaluate(update.Previous.Initializer!, frame);
            frame.Scopes[^1].Add(update.Previous.Variable.Id);
            var result = Evaluate(update.Update, frame);
            Invoke(update.Setter, frame);
            return result;
        }
        finally { EndScope(frame); }
    }
}

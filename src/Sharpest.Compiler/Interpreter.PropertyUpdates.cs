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
            foreach (var position in update.Target.IndexEvaluationOrder ?? Enumerable.Range(0, update.Indices.Count).ToArray())
            {
                var index = update.Indices[position];
                frame[index.Id] = Evaluate(update.Target.Indices[position], frame);
                frame.Scopes[^1].Add(index.Id);
            }
            var previous = Evaluate(update.Previous.Initializer!, frame);
            Adopt(previous);
            frame[update.Previous.Variable.Id] = previous;
            frame.Scopes[^1].Add(update.Previous.Variable.Id);
            if (update.OnlyWhenNull && previous.Variant!.Tag != 0)
                return update.Type.IsCopy ? update.Type == previous.Type ? previous : previous.Variant.Payload! : RuntimeValue.Default(TypeSymbol.Void);
            RuntimeValue result;
            if (update.Type.IsCopy) result = Evaluate(update.Update, frame);
            else
            {
                CoalesceAssign((HirCoalesceAssign)update.Update, frame);
                result = RuntimeValue.Default(TypeSymbol.Void);
            }
            Invoke(update.Setter, frame);
            return result;
        }
        finally { EndScope(frame); }
    }
}

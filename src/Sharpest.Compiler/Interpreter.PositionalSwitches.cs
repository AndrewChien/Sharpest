namespace Sharpest.Compiler;

public sealed partial class Interpreter
{
    private RuntimeValue EvaluatePositionalSwitch(HirSwitch selection, Frame frame)
    {
        frame.Scopes.Add([]);
        try
        {
            var input = Evaluate(selection.Input, frame);
            Adopt(input);
            if (selection.PreservesCopyReceiver)
            {
                frame.Places[selection.Variable.Id] = BorrowPlace(selection.Input, frame);
                frame.Borrowed.Add(selection.Variable.Id);
            }
            else frame[selection.Variable.Id] = input;
            frame.Scopes[^1].Add(selection.Variable.Id);
            foreach (var arm in selection.Arms)
            {
                frame.Scopes.Add([]);
                try
                {
                    foreach (var local in arm.OutputLocals) Execute(new HirDeclare(local, null, local.Location), frame);
                    if (FullExpression(arm.Test!, frame).Scalar == 0) continue;
                    if (arm.Guard is not null && FullExpression(arm.Guard, frame).Scalar == 0) continue;
                    return Evaluate(arm.Value, frame);
                }
                finally { EndScope(frame); }
            }
            throw new InvalidOperationException("Exhaustive positional switch had no matching arm.");
        }
        finally { EndScope(frame); }
    }
}

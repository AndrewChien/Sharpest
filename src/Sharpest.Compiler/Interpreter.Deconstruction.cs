namespace Sharpest.Compiler;

public sealed partial class Interpreter
{
    private RuntimeValue EvaluateDeconstruction(HirDeconstruction deconstruction, Frame frame)
    {
        frame.Scopes.Add([]);
        try
        {
            foreach (var declaration in deconstruction.Locals)
            {
                var value = declaration.Initializer is null ? RuntimeValue.Uninitialized(declaration.Variable.Type)
                    : Evaluate(declaration.Initializer, frame);
                Adopt(value);
                frame[declaration.Variable.Id] = value;
                frame.Scopes[^1].Add(declaration.Variable.Id);
            }
            _ = Evaluate(deconstruction.Call, frame);
            return Evaluate(deconstruction.Result, frame);
        }
        finally { EndScope(frame); }
    }
}

namespace Sharpest.Compiler;

public sealed partial class Interpreter
{
    private RuntimeValue EvaluatePatternQuery(HirPatternQuery query, Frame frame)
    {
        frame.Scopes.Add([]);
        try
        {
            foreach (var declaration in query.Locals)
            {
                if (declaration.Initializer is HirBorrowArgument borrowed)
                {
                    frame.Places[declaration.Variable.Id] = BorrowPlace(borrowed.Value, frame);
                    frame.Borrowed.Add(declaration.Variable.Id);
                }
                else
                {
                    var value = declaration.Initializer is null ? RuntimeValue.Uninitialized(declaration.Variable.Type)
                        : Evaluate(declaration.Initializer, frame);
                    Adopt(value);
                    frame[declaration.Variable.Id] = value;
                }
                frame.Scopes[^1].Add(declaration.Variable.Id);
            }
            var matched = Evaluate(query.Test, frame).Scalar != 0;
            if (matched)
                foreach (var binding in query.Bindings) frame[binding.Variable.Id] = Evaluate(binding.Value, frame);
            return new(TypeSymbol.Bool, matched ? 1 : 0);
        }
        finally { EndScope(frame); }
    }
}

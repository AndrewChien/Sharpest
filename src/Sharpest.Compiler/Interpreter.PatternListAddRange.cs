namespace Sharpest.Compiler;

public sealed partial class Interpreter
{
    private RuntimeValue EvaluatePatternListAddRange(HirPatternListAddRange add, Frame frame)
    {
        var target = BorrowPlace(add.Receiver, frame);
        var source = BorrowPlace(add.Source, frame);
        frame.Scopes.Add([]);
        try
        {
            Bind(add.Target, target);
            Bind(add.Input, source);
            Execute(add.Body, frame);
            return new(TypeSymbol.Void);
        }
        finally { EndScope(frame); }

        void Bind(VariableSymbol variable, RuntimePlace place)
        {
            frame.Places.Add(variable.Id, place);
            frame.Borrowed.Add(variable.Id);
            frame.ReferenceLocals.Add(variable.Id);
            frame.Scopes[^1].Add(variable.Id);
        }
    }
}

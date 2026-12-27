namespace Sharpest.Compiler;

internal sealed partial class LlvmEmitter
{
    // An out place cannot escape through a result. A single owning output of a void
    // function can therefore live in the callee and travel back as a native value.
    // Keep the existing indirect convention for large opaque variant returns.
    private static int ReturnedOutput(FunctionSymbol function)
    {
        if (function.ReturnMode != ParameterMode.Value || function.ReturnType != TypeSymbol.Void) return -1;
        var output = -1;
        for (var i = 0; i < function.Parameters.Count; i++)
            if (function.Parameters[i].Mode == ParameterMode.Out)
            {
                if (output != -1) return -1;
                output = i;
            }
        if (output == -1) return -1;
        var type = function.Parameters[output].Type;
        return type.IsCopy || type.IsBorrowedValue || type is VariantTypeSymbol && TargetLayout.Get(type).Size > 8
            ? -1 : output;
    }
}

namespace Sharpest.Compiler;

internal sealed partial class LlvmEmitter
{
    private static string NativeValueType(TypeSymbol type) => NativeAbi.IsIndirectValue(type) ? "ptr" : Type(NativeAbi.RegisterType(type));

    private void EmitNativeValueImport(FunctionSymbol function)
    {
        var result = function.ReturnType;
        var indirect = NativeAbi.IsIndirectValue(result);
        var parameters = function.Parameters.Select((p, index) => $"{(p.Mode == ParameterMode.Value ? Type(p.Type) : "ptr")} %a{index}");
        Line($"define internal {Type(result)} @sharpest_import_{function.Id}({string.Join(", ", parameters)}) {{");
        Line("entry:");
        if (NativeAbi.IsStruct(result)) Line($"  %return = alloca {Type(result)}, align 16");
        for (var index = 0; index < function.Parameters.Count; index++)
        {
            var parameter = function.Parameters[index];
            if (parameter.Mode == ParameterMode.Value && NativeAbi.IsStruct(parameter.Type))
                Line($"  %a{index}_copy = alloca {Type(parameter.Type)}, align 16");
        }
        var inputs = new List<string>();
        if (indirect) inputs.Add($"ptr sret({Type(result)}) align {TargetLayout.Get(result).Alignment} %return");
        for (var index = 0; index < function.Parameters.Count; index++)
        {
            var parameter = function.Parameters[index];
            var type = Type(parameter.Type);
            if (parameter.Mode != ParameterMode.Value) inputs.Add($"ptr %a{index}");
            else if (parameter.Type is SpanTypeSymbol)
            {
                Line($"  %a{index}_data = extractvalue {type} %a{index}, 0");
                inputs.Add($"ptr %a{index}_data");
                if (!parameter.NativePointerOnly)
                {
                    Line($"  %a{index}_length = extractvalue {type} %a{index}, 1");
                    inputs.Add($"i32 %a{index}_length");
                }
            }
            else if (NativeAbi.IsStruct(parameter.Type))
            {
                var carrier = NativeValueType(parameter.Type);
                // Initialize small padding bits before viewing the aggregate as an integer.
                if (!NativeAbi.IsIndirectValue(parameter.Type)) Line($"  store {carrier} 0, ptr %a{index}_copy, align 16");
                Line($"  store {type} %a{index}, ptr %a{index}_copy, align 16");
                if (NativeAbi.IsIndirectValue(parameter.Type)) inputs.Add($"ptr %a{index}_copy");
                else
                {
                    Line($"  %a{index}_bits = load {carrier}, ptr %a{index}_copy, align 16");
                    inputs.Add($"{carrier} %a{index}_bits");
                }
            }
            else inputs.Add($"{type} %a{index}");
        }
        Line($"  %callee = load ptr, ptr @__imp_{function.NativeImport!.EntryPoint}");
        var returnType = indirect ? "void" : NativeValueType(result);
        Line($"  {(returnType == "void" ? "" : "%native_result = ")}call {returnType} %callee({string.Join(", ", inputs)})");
        if (NativeAbi.IsStruct(result))
        {
            if (!indirect) Line($"  store {returnType} %native_result, ptr %return, align 16");
            Line($"  %result = load {Type(result)}, ptr %return, align 16");
            Line($"  ret {Type(result)} %result");
        }
        else Line(result == TypeSymbol.Void ? "  ret void" : $"  ret {Type(result)} %native_result");
        Line("}");
    }
}

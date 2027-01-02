using System.Reflection.Emit;
using System.Runtime.InteropServices;

namespace Sharpest.Compiler;

public sealed partial class Interpreter
{
    private readonly Dictionary<string, nint> nativeLibraries = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<int, Func<object?[], object?>> nativeCalls = [];

    private RuntimeValue InvokeNativeImport(FunctionSymbol function, RuntimeArgument[] arguments)
    {
        if (!OperatingSystem.IsWindows() || RuntimeInformation.ProcessArchitecture != Architecture.X64)
            throw new PlatformNotSupportedException("原生导入解释执行当前需要 Windows x64。");
        if (!nativeCalls.TryGetValue(function.Id, out var call))
        {
            var import = function.NativeImport!;
            var localPath = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(function.Location.Path))!, import.Library);
            var path = File.Exists(localPath) ? localPath : import.Library;
            if (!nativeLibraries.TryGetValue(path, out var library))
            {
                library = NativeLibrary.Load(path);
                nativeLibraries.Add(path, library);
            }
            var address = NativeLibrary.GetExport(library, import.EntryPoint);
            var inputs = function.Parameters.Select(parameter => NativeScalarType(parameter.Type)).ToArray();
            var result = function.ReturnType == TypeSymbol.Void ? typeof(void) : NativeScalarType(function.ReturnType);
            var bridge = new DynamicMethod("SharpestNativeImport", typeof(object), [typeof(object[])]);
            var il = bridge.GetILGenerator();
            for (var index = 0; index < inputs.Length; index++)
            {
                il.Emit(OpCodes.Ldarg_0);
                il.Emit(OpCodes.Ldc_I4, index);
                il.Emit(OpCodes.Ldelem_Ref);
                il.Emit(OpCodes.Unbox_Any, inputs[index]);
            }
            il.Emit(OpCodes.Ldc_I8, (long)address);
            il.Emit(OpCodes.Conv_I);
            il.EmitCalli(OpCodes.Calli, CallingConvention.Cdecl, result, inputs);
            if (result == typeof(void)) il.Emit(OpCodes.Ldnull);
            else il.Emit(OpCodes.Box, result);
            il.Emit(OpCodes.Ret);
            call = bridge.CreateDelegate<Func<object?[], object?>>();
            nativeCalls.Add(function.Id, call);
        }
        var values = arguments.Select((argument, index) => NativeScalarValue(argument.Value!, function.Parameters[index].Type)).ToArray();
        var returned = call(values);
        return new(function.ReturnType, NativeScalarBits(returned, function.ReturnType));
    }

    private void ReleaseNativeImports()
    {
        nativeCalls.Clear();
        foreach (var library in nativeLibraries.Values) NativeLibrary.Free(library);
        nativeLibraries.Clear();
    }

    private static Type NativeScalarType(TypeSymbol type) => type.Name switch
    {
        "byte" => typeof(byte), "sbyte" => typeof(sbyte), "short" => typeof(short), "ushort" or "char" => typeof(ushort),
        "int" => typeof(int), "uint" => typeof(uint), "long" => typeof(long), "ulong" => typeof(ulong),
        "nint" => typeof(nint), "nuint" => typeof(nuint), "float" => typeof(float), "double" => typeof(double),
        _ => throw new InvalidOperationException("不支持的原生数值类型。")
    };

    private static object NativeScalarValue(RuntimeValue value, TypeSymbol type) => type.Name switch
    {
        "byte" => (object)(byte)value.Scalar, "sbyte" => (object)(sbyte)value.Scalar, "short" => (object)(short)value.Scalar,
        "ushort" or "char" => (object)(ushort)value.Scalar, "int" => (object)(int)value.Scalar, "uint" => (object)(uint)value.Scalar,
        "long" => (object)value.Scalar, "ulong" => (object)(ulong)value.Scalar, "nint" => (object)(nint)value.Scalar, "nuint" => (object)(nuint)value.Scalar,
        "float" => (object)BitConverter.Int32BitsToSingle((int)value.Scalar), "double" => (object)BitConverter.Int64BitsToDouble(value.Scalar),
        _ => throw new InvalidOperationException("不支持的原生数值类型。")
    };

    private static long NativeScalarBits(object? value, TypeSymbol type) => type.Name switch
    {
        "void" => 0, "byte" => (byte)value!, "sbyte" => (sbyte)value!, "short" => (short)value!,
        "ushort" or "char" => (ushort)value!, "int" => (int)value!, "uint" => (uint)value!,
        "long" => (long)value!, "ulong" => unchecked((long)(ulong)value!), "nint" => (long)(nint)value!, "nuint" => unchecked((long)(nuint)value!),
        "float" => BitConverter.SingleToInt32Bits((float)value!), "double" => BitConverter.DoubleToInt64Bits((double)value!),
        _ => throw new InvalidOperationException("不支持的原生数值类型。")
    };
}

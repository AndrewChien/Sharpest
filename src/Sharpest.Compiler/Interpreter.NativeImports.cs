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
        var hasBuffers = function.Parameters.Any(parameter => parameter.Type is SpanTypeSymbol);
        var hasStructs = NativeAbi.IsStruct(function.ReturnType) || function.Parameters.Any(parameter => NativeAbi.IsStruct(parameter.Type) ||
            parameter.Type is SpanTypeSymbol { ElementType: NamedTypeSymbol { HasSequentialNativeLayout: true } });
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
            var inputs = function.Parameters.SelectMany(parameter => parameter.Type is SpanTypeSymbol
                ? parameter.NativePointerOnly ? new[] { typeof(nint) } : new[] { typeof(nint), typeof(int) }
                : new[] { parameter.Mode == ParameterMode.Value
                    ? NativeAbi.IsIndirectValue(parameter.Type) ? typeof(nint) : NativeScalarType(NativeAbi.RegisterType(parameter.Type))
                    : hasBuffers || hasStructs ? typeof(nint) : NativeScalarType(parameter.Type).MakeByRefType() }).ToArray();
            var indirectResult = NativeAbi.IsIndirectValue(function.ReturnType);
            if (indirectResult) inputs = inputs.Prepend(typeof(nint)).ToArray();
            // Win64 returns the hidden result buffer address in RAX.
            var result = indirectResult ? typeof(nint) : function.ReturnType == TypeSymbol.Void
                ? typeof(void) : NativeScalarType(NativeAbi.RegisterType(function.ReturnType));
            var bridge = new DynamicMethod("SharpestNativeImport", typeof(object), [typeof(object[])]);
            var il = bridge.GetILGenerator();
            for (var index = 0; index < inputs.Length; index++)
            {
                il.Emit(OpCodes.Ldarg_0);
                il.Emit(OpCodes.Ldc_I4, index);
                il.Emit(OpCodes.Ldelem_Ref);
                if (!inputs[index].IsByRef) il.Emit(OpCodes.Unbox_Any, inputs[index]);
                else
                {
                    // Pin the scalar box while unmanaged code holds its interior address.
                    var pinned = il.DeclareLocal(inputs[index], pinned: true);
                    il.Emit(OpCodes.Unbox, inputs[index].GetElementType()!);
                    il.Emit(OpCodes.Stloc, pinned);
                    il.Emit(OpCodes.Ldloc, pinned);
                }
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
        if (hasStructs) return InvokeNativeStructImport(function, arguments, call);
        if (hasBuffers) return InvokeNativeBufferImport(function, arguments, call);
        var values = new object?[arguments.Length];
        var borrowed = new Dictionary<(object Root, string Fields), object>();
        for (var index = 0; index < arguments.Length; index++)
        {
            var parameter = function.Parameters[index];
            if (parameter.Mode == ParameterMode.Value) values[index] = NativeScalarValue(arguments[index].Value!, parameter.Type);
            else
            {
                var place = arguments[index].Reference!;
                var identity = NativePlaceIdentity(place);
                if (!borrowed.TryGetValue(identity, out var value))
                {
                    value = NativeScalarValue(parameter.Mode == ParameterMode.Out
                        ? RuntimeValue.Default(parameter.Type) : place.Read().RequireInitialized(), parameter.Type);
                    borrowed.Add(identity, value);
                }
                values[index] = value;
            }
        }
        var returned = call(values);
        for (var index = 0; index < arguments.Length; index++)
            if (function.Parameters[index].Mode is ParameterMode.Ref or ParameterMode.Out)
            {
                var type = function.Parameters[index].Type;
                arguments[index].Reference!.Write(new(type, NativeScalarBits(values[index], type)));
            }
        return new(function.ReturnType, NativeScalarBits(returned, function.ReturnType));
    }

    private static (object Root, string Fields) NativePlaceIdentity(RuntimePlace place)
    {
        object root = place.Root;
        var fields = new List<int>();
        var value = place.Root.Value;
        foreach (var field in place.Fields)
        {
            if ((value.Object ?? (object?)value.List?.Buffer.Object ?? (value.Type is SpanTypeSymbol ? value.Fields : null)) is { } storage)
            {
                root = storage;
                fields.Clear();
            }
            fields.Add(field);
            value = field == -1 ? value.Variant!.Payload! : value.ReadField(field);
        }
        return (root, string.Join(".", fields));
    }

    private void ReleaseNativeImports()
    {
        nativeCalls.Clear();
        foreach (var library in nativeLibraries.Values) NativeLibrary.Free(library);
        nativeLibraries.Clear();
    }

    private static Type NativeScalarType(TypeSymbol type) => IntegerTypes.Storage(type).Name switch
    {
        "byte" => typeof(byte), "sbyte" => typeof(sbyte), "short" => typeof(short), "ushort" or "char" => typeof(ushort),
        "int" => typeof(int), "uint" => typeof(uint), "long" => typeof(long), "ulong" => typeof(ulong),
        "nint" => typeof(nint), "nuint" => typeof(nuint), "float" => typeof(float), "double" => typeof(double),
        _ => throw new InvalidOperationException("不支持的原生数值类型。")
    };

    private static object NativeScalarValue(RuntimeValue value, TypeSymbol type) => IntegerTypes.Storage(type).Name switch
    {
        "byte" => (object)(byte)value.Scalar, "sbyte" => (object)(sbyte)value.Scalar, "short" => (object)(short)value.Scalar,
        "ushort" or "char" => (object)(ushort)value.Scalar, "int" => (object)(int)value.Scalar, "uint" => (object)(uint)value.Scalar,
        "long" => (object)value.Scalar, "ulong" => (object)(ulong)value.Scalar, "nint" => (object)(nint)value.Scalar, "nuint" => (object)(nuint)value.Scalar,
        "float" => (object)BitConverter.Int32BitsToSingle((int)value.Scalar), "double" => (object)BitConverter.Int64BitsToDouble(value.Scalar),
        _ => throw new InvalidOperationException("不支持的原生数值类型。")
    };

    private static long NativeScalarBits(object? value, TypeSymbol type) => IntegerTypes.Storage(type).Name switch
    {
        "void" => 0, "byte" => (byte)value!, "sbyte" => (sbyte)value!, "short" => (short)value!,
        "ushort" or "char" => (ushort)value!, "int" => (int)value!, "uint" => (uint)value!,
        "long" => (long)value!, "ulong" => unchecked((long)(ulong)value!), "nint" => (long)(nint)value!, "nuint" => unchecked((long)(nuint)value!),
        "float" => BitConverter.SingleToInt32Bits((float)value!), "double" => BitConverter.DoubleToInt64Bits((double)value!),
        _ => throw new InvalidOperationException("不支持的原生数值类型。")
    };
}

using System.Runtime.InteropServices;

namespace Sharpest.Compiler;

public sealed partial class Interpreter
{
    private sealed record NativeBuffer(RuntimeValue Storage, TypeSymbol Element, Array Values, nint Address);

    private RuntimeValue InvokeNativeBufferImport(FunctionSymbol function, RuntimeArgument[] arguments, Func<object?[], object?> call)
    {
        var pins = new List<GCHandle>();
        try
        {
            var buffers = new Dictionary<object, NativeBuffer>(ReferenceEqualityComparer.Instance);
            for (var index = 0; index < arguments.Length; index++)
                if (function.Parameters[index].Type is SpanTypeSymbol span)
                {
                    var view = arguments[index].Value!.RequireInitialized().View!;
                    var key = NativeBufferIdentity(view.Storage);
                    if (!buffers.TryGetValue(key, out var buffer))
                    {
                        var values = Array.CreateInstance(NativeScalarType(span.ElementType), SequenceLength(view.Storage));
                        buffer = new(view.Storage, span.ElementType, values, values.Length == 0 ? 0 : Pin(values));
                        buffers.Add(key, buffer);
                    }
                    for (var offset = view.Offset; offset < view.Offset + view.Length; offset++)
                        buffer.Values.SetValue(NativeScalarValue(view.Storage.ReadField(offset).RequireInitialized(), span.ElementType), offset);
                }
            var inputs = new List<object?>();
            var borrowed = new Dictionary<(object Root, string Fields), (Array Values, nint Address, int Offset)>();
            var outputs = new List<(RuntimePlace Place, TypeSymbol Type, Array Values, int Offset)>();
            for (var index = 0; index < arguments.Length; index++)
            {
                var parameter = function.Parameters[index];
                if (parameter.Type is SpanTypeSymbol)
                {
                    var view = arguments[index].Value!.View!;
                    var buffer = buffers[NativeBufferIdentity(view.Storage)];
                    inputs.Add(buffer.Address + (nint)view.Offset * TargetLayout.Get(buffer.Element).Size);
                    if (!parameter.NativePointerOnly) inputs.Add(view.Length);
                }
                else if (parameter.Mode == ParameterMode.Value) inputs.Add(NativeScalarValue(arguments[index].Value!, parameter.Type));
                else
                {
                    var place = arguments[index].Reference!;
                    var identity = NativePlaceIdentity(place);
                    if (!borrowed.TryGetValue(identity, out var storage))
                    {
                        var value = NativeScalarValue(parameter.Mode == ParameterMode.Out
                            ? RuntimeValue.Default(parameter.Type) : place.Read().RequireInitialized(), parameter.Type);
                        if (buffers.TryGetValue(identity.Root, out var buffer) && int.TryParse(identity.Fields, out var offset))
                        {
                            buffer.Values.SetValue(value, offset);
                            storage = (buffer.Values, buffer.Address + (nint)offset * TargetLayout.Get(parameter.Type).Size, offset);
                        }
                        else
                        {
                            var values = Array.CreateInstance(NativeScalarType(parameter.Type), 1);
                            values.SetValue(value, 0);
                            storage = (values, Pin(values), 0);
                        }
                        borrowed.Add(identity, storage);
                    }
                    inputs.Add(storage.Address);
                    if (parameter.Mode is ParameterMode.Ref or ParameterMode.Out)
                        outputs.Add((place, parameter.Type, storage.Values, storage.Offset));
                }
            }
            var returned = call(inputs.ToArray());
            for (var index = 0; index < arguments.Length; index++)
                if (function.Parameters[index].Type is SpanTypeSymbol { ReadOnly: false })
                {
                    var view = arguments[index].Value!.View!;
                    var buffer = buffers[NativeBufferIdentity(view.Storage)];
                    for (var offset = view.Offset; offset < view.Offset + view.Length; offset++)
                        buffer.Storage.WithField(offset, new(buffer.Element, NativeScalarBits(buffer.Values.GetValue(offset), buffer.Element)));
                }
            foreach (var output in outputs)
                output.Place.Write(new(output.Type, NativeScalarBits(output.Values.GetValue(output.Offset), output.Type)));
            return new(function.ReturnType, NativeScalarBits(returned, function.ReturnType));
        }
        finally
        {
            foreach (var pin in pins) pin.Free();
        }

        nint Pin(Array values)
        {
            var pin = GCHandle.Alloc(values, GCHandleType.Pinned);
            pins.Add(pin);
            return pin.AddrOfPinnedObject();
        }
    }

    private static object NativeBufferIdentity(RuntimeValue storage) =>
        storage.Object ?? (object?)storage.List?.Buffer.Object ?? storage.Fields!;
}

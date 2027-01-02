using System.Buffers.Binary;
using System.Runtime.InteropServices;

namespace Sharpest.Compiler;

public sealed partial class Interpreter
{
    private sealed record NativeStorageRegion(object Root, int[] Fields, TypeSymbol Element, bool Sequence, byte[] Bytes, int Start, nint Address);

    private RuntimeValue InvokeNativeStructImport(FunctionSymbol function, RuntimeArgument[] arguments, Func<object?[], object?> call)
    {
        var regions = new List<NativeStorageRegion>();
        var pins = new List<GCHandle>();
        try
        {
            // Views establish the whole backing sequence so element and nested-field aliases share addresses.
            for (var index = 0; index < arguments.Length; index++)
                if (function.Parameters[index].Type is SpanTypeSymbol span)
                {
                    var view = arguments[index].Value!.RequireInitialized().View!;
                    var root = NativeBufferIdentity(view.Storage);
                    if (!regions.Any(region => ReferenceEquals(region.Root, root)))
                        AddRegion(root, [], span.ElementType, true, SequenceLength(view.Storage));
                }
            var references = function.Parameters.Select((parameter, index) => (Parameter: parameter, Index: index))
                .Where(input => input.Parameter.Mode != ParameterMode.Value)
                .Select(input =>
                {
                    var identity = NativePlaceIdentity(arguments[input.Index].Reference!);
                    var fields = identity.Fields.Length == 0 ? [] : identity.Fields.Split('.').Select(int.Parse).ToArray();
                    return (input.Parameter, input.Index, identity.Root, Fields: fields);
                }).OrderBy(input => input.Fields.Length).ToArray();
            // The broadest supplied structure must exist before its nested references are mapped.
            foreach (var input in references)
                if (!regions.Any(region => Covers(region, input.Root, input.Fields)))
                    AddRegion(input.Root, input.Fields, input.Parameter.Type, false, 1);

            for (var index = 0; index < arguments.Length; index++)
                if (function.Parameters[index].Type is SpanTypeSymbol span)
                {
                    var view = arguments[index].Value!.View!;
                    var region = regions.Single(region => ReferenceEquals(region.Root, NativeBufferIdentity(view.Storage)));
                    for (var offset = view.Offset; offset < view.Offset + view.Length; offset++)
                        WriteNativeStorage(region.Bytes.AsSpan(region.Start + checked(offset * TargetLayout.Get(span.ElementType).Size)),
                            view.Storage.ReadField(offset).RequireInitialized());
                }
            foreach (var input in references)
                if (input.Parameter.Mode != ParameterMode.Out)
                {
                    var (region, offset) = Locate(input.Root, input.Fields);
                    WriteNativeStorage(region.Bytes.AsSpan(region.Start + offset), arguments[input.Index].Reference!.Read().RequireInitialized());
                }
            var valueRegions = new NativeStorageRegion?[arguments.Length];
            for (var index = 0; index < arguments.Length; index++)
                if (function.Parameters[index] is { Mode: ParameterMode.Value } parameter && NativeAbi.IsStruct(parameter.Type))
                {
                    var region = AddRegion(new object(), [], parameter.Type, false, 1);
                    valueRegions[index] = region;
                    WriteNativeStorage(region.Bytes.AsSpan(region.Start), arguments[index].Value!.RequireInitialized());
                }
            var resultRegion = NativeAbi.IsStruct(function.ReturnType) ? AddRegion(new object(), [], function.ReturnType, false, 1) : null;
            var inputs = new List<object?>();
            if (NativeAbi.IsIndirectValue(function.ReturnType)) inputs.Add(resultRegion!.Address);
            for (var index = 0; index < arguments.Length; index++)
            {
                var parameter = function.Parameters[index];
                if (parameter.Type is SpanTypeSymbol span)
                {
                    var view = arguments[index].Value!.View!;
                    var region = regions.Single(region => ReferenceEquals(region.Root, NativeBufferIdentity(view.Storage)));
                    inputs.Add(region.Address + checked((nint)view.Offset * TargetLayout.Get(span.ElementType).Size));
                    if (!parameter.NativePointerOnly) inputs.Add(view.Length);
                }
                else if (valueRegions[index] is { } valueRegion)
                {
                    if (NativeAbi.IsIndirectValue(parameter.Type)) inputs.Add(valueRegion.Address);
                    else
                    {
                        var carrier = NativeAbi.RegisterType(parameter.Type);
                        inputs.Add(NativeScalarValue(ReadNativeStorage(valueRegion.Bytes.AsSpan(valueRegion.Start), carrier), carrier));
                    }
                }
                else if (parameter.Mode == ParameterMode.Value) inputs.Add(NativeScalarValue(arguments[index].Value!, parameter.Type));
                else
                {
                    var input = references.Single(input => input.Index == index);
                    var (region, offset) = Locate(input.Root, input.Fields);
                    inputs.Add(region.Address + offset);
                }
            }
            var returned = call(inputs.ToArray());
            for (var index = 0; index < arguments.Length; index++)
                if (function.Parameters[index].Type is SpanTypeSymbol { ReadOnly: false } span)
                {
                    var view = arguments[index].Value!.View!;
                    var region = regions.Single(region => ReferenceEquals(region.Root, NativeBufferIdentity(view.Storage)));
                    for (var offset = view.Offset; offset < view.Offset + view.Length; offset++)
                        view.Storage.WithField(offset, ReadNativeStorage(
                            region.Bytes.AsSpan(region.Start + checked(offset * TargetLayout.Get(span.ElementType).Size)), span.ElementType));
                }
            foreach (var input in references)
                if (input.Parameter.Mode is ParameterMode.Ref or ParameterMode.Out)
                {
                    var (region, offset) = Locate(input.Root, input.Fields);
                    arguments[input.Index].Reference!.Write(ReadNativeStorage(region.Bytes.AsSpan(region.Start + offset), input.Parameter.Type));
                }
            if (resultRegion is not null)
            {
                if (!NativeAbi.IsIndirectValue(function.ReturnType))
                {
                    var carrier = NativeAbi.RegisterType(function.ReturnType);
                    WriteNativeStorage(resultRegion.Bytes.AsSpan(resultRegion.Start), new(carrier, NativeScalarBits(returned, carrier)));
                }
                return ReadNativeStorage(resultRegion.Bytes.AsSpan(resultRegion.Start), function.ReturnType);
            }
            return new(function.ReturnType, NativeScalarBits(returned, function.ReturnType));
        }
        finally
        {
            foreach (var pin in pins) pin.Free();
        }

        NativeStorageRegion AddRegion(object root, int[] fields, TypeSymbol element, bool sequence, int count)
        {
            var size = checked(TargetLayout.Get(element).Size * count);
            var bytes = new byte[checked(size + 15)];
            var start = 0;
            nint address = 0;
            if (size != 0)
            {
                var pin = GCHandle.Alloc(bytes, GCHandleType.Pinned);
                pins.Add(pin);
                var raw = pin.AddrOfPinnedObject();
                start = (int)((16 - ((long)raw & 15)) & 15);
                address = raw + start;
            }
            var region = new NativeStorageRegion(root, fields, element, sequence, bytes, start, address);
            regions.Add(region);
            return region;
        }

        static bool Covers(NativeStorageRegion region, object root, int[] fields) =>
            ReferenceEquals(region.Root, root) && fields.AsSpan().StartsWith(region.Fields) &&
            (!region.Sequence || fields.Length > region.Fields.Length);

        (NativeStorageRegion Region, int Offset) Locate(object root, int[] fields)
        {
            var region = regions.Single(region => Covers(region, root, fields));
            var cursor = region.Fields.Length;
            var type = region.Element;
            var offset = region.Sequence ? checked(fields[cursor++] * TargetLayout.Get(type).Size) : 0;
            for (; cursor < fields.Length; cursor++)
            {
                var field = TargetLayout.Get(type).Fields[fields[cursor]];
                offset = checked(offset + field.Offset);
                type = field.Field.Type;
            }
            return (region, offset);
        }
    }

    private static void WriteNativeStorage(Span<byte> bytes, RuntimeValue value)
    {
        if (value.Type is NamedTypeSymbol)
        {
            foreach (var field in TargetLayout.Get(value.Type).Fields)
                WriteNativeStorage(bytes[field.Offset..], value.ReadField(field.Field.Index).RequireInitialized());
            return;
        }
        switch (TargetLayout.Get(value.Type).Size)
        {
            case 1: bytes[0] = unchecked((byte)value.Scalar); break;
            case 2: BinaryPrimitives.WriteUInt16LittleEndian(bytes, unchecked((ushort)value.Scalar)); break;
            case 4: BinaryPrimitives.WriteUInt32LittleEndian(bytes, unchecked((uint)value.Scalar)); break;
            case 8: BinaryPrimitives.WriteUInt64LittleEndian(bytes, unchecked((ulong)value.Scalar)); break;
        }
    }

    private static RuntimeValue ReadNativeStorage(ReadOnlySpan<byte> bytes, TypeSymbol type)
    {
        if (type is NamedTypeSymbol named)
        {
            var fields = new RuntimeValue[named.Fields.Count];
            foreach (var field in TargetLayout.Get(type).Fields)
                fields[field.Field.Index] = ReadNativeStorage(bytes[field.Offset..], field.Field.Type);
            return new(type, Fields: fields);
        }
        long bits = TargetLayout.Get(type).Size switch
        {
            1 => bytes[0], 2 => BinaryPrimitives.ReadUInt16LittleEndian(bytes),
            4 => BinaryPrimitives.ReadUInt32LittleEndian(bytes), 8 => BinaryPrimitives.ReadInt64LittleEndian(bytes),
            _ => throw new InvalidOperationException("不支持的原生字段宽度。")
        };
        var storage = IntegerTypes.Storage(type);
        return new(type, IntegerTypes.IsInteger(storage) ? IntegerTypes.Truncate(bits, storage) : bits);
    }
}

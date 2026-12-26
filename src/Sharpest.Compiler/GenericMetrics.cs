using System.Buffers.Binary;
using System.Reflection.PortableExecutable;
using System.Text;
using System.Text.RegularExpressions;

namespace Sharpest.Compiler;

public sealed record GenericInstantiationMetrics(int SymbolId, string Definition, string Instance,
    IReadOnlyList<string> TypeArguments, double BindingMilliseconds, int? LlvmIrBytes = null,
    int? ObjectCodeExtentBytes = null);
public sealed record GenericDefinitionMetrics(string Definition, int InstanceCount,
    double BindingMilliseconds, int? LlvmIrBytes, int? ObjectCodeExtentBytes);

internal static class GenericMetrics
{
    public static void RecordIr(List<GenericInstantiationMetrics> entries, string ir)
    {
        for (var i = 0; i < entries.Count; i++)
        {
            var header = Regex.Match(ir, $@"(?m)^define internal [^\r\n]* @s{entries[i].SymbolId}\(");
            var start = header.Index;
            var end = ir.IndexOf("\n}", start, StringComparison.Ordinal) + 2;
            entries[i] = entries[i] with { LlvmIrBytes = Encoding.UTF8.GetByteCount(ir.AsSpan(start, end - start)) };
        }
    }

    public static void RecordObject(List<GenericInstantiationMetrics> entries, string path)
    {
        if (entries.Count == 0) return;
        using var stream = File.OpenRead(path);
        using var pe = new PEReader(stream);
        var headers = pe.PEHeaders;
        if (!headers.IsCoffOnly || headers.CoffHeader.Machine != Machine.Amd64)
            throw new InvalidOperationException("泛型代码体积观察需要 x64 COFF 对象。");
        var image = pe.GetEntireImage().GetContent().AsSpan();
        var table = headers.CoffHeader.PointerToSymbolTable;
        var count = headers.CoffHeader.NumberOfSymbols;
        var functions = new List<(string Name, int Section, int Offset)>();
        for (var index = 0; index < count;)
        {
            var symbol = image.Slice(checked(table + index * 18), 18);
            var section = BinaryPrimitives.ReadInt16LittleEndian(symbol[12..]);
            if (section > 0 && (BinaryPrimitives.ReadUInt16LittleEndian(symbol[14..]) & 0x20) != 0)
            {
                var name = symbol[..8];
                if (BinaryPrimitives.ReadInt32LittleEndian(name) == 0)
                    name = image[checked(table + count * 18 + BinaryPrimitives.ReadInt32LittleEndian(name[4..]))..];
                var end = name.IndexOf((byte)0);
                if (end >= 0) name = name[..end];
                functions.Add((Encoding.UTF8.GetString(name), section, BinaryPrimitives.ReadInt32LittleEndian(symbol[8..])));
            }
            index += 1 + symbol[17];
        }
        for (var i = 0; i < entries.Count; i++)
        {
            var function = functions.FirstOrDefault(f => f.Name == $"s{entries[i].SymbolId}");
            var extent = 0;
            if (function.Section != 0)
            {
                var end = functions.Where(f => f.Section == function.Section && f.Offset > function.Offset)
                    .Select(f => f.Offset).DefaultIfEmpty(headers.SectionHeaders[function.Section - 1].SizeOfRawData).Min();
                extent = checked(end - function.Offset);
            }
            entries[i] = entries[i] with { ObjectCodeExtentBytes = extent };
        }
    }
}

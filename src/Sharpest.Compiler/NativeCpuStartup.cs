using System.Buffers.Binary;
using System.Reflection.PortableExecutable;

namespace Sharpest.Compiler;

internal static class NativeCpuStartup
{
    internal static string? Emit(string objectPath, bool library, bool optimize)
    {
        if (!NeedsInitialization(objectPath)) return null;
        var ir = "target triple = \"x86_64-pc-windows-msvc\"\n" +
            "declare i32 @__isa_available_init()\n" + (library ? """
            define i32 @sharpest_dll_entry(ptr %module, i32 %reason, ptr %reserved) {
              %attach = icmp eq i32 %reason, 1
              br i1 %attach, label %initialize, label %done
            initialize:
              %ignored = call i32 @__isa_available_init()
              br label %done
            done:
              ret i32 1
            }
            """ : """
            declare void @sharpest_entry() noreturn
            define void @sharpest_runtime_entry() noreturn {
              %ignored = call i32 @__isa_available_init()
              call void @sharpest_entry()
              unreachable
            }
            """);
        var path = Path.ChangeExtension(objectPath, ".startup.obj");
        File.WriteAllText(Path.ChangeExtension(path, ".ll"), ir);
        NativeLlvm.EmitObject(ir, path, optimize, codegenIrPath: Path.ChangeExtension(path, ".codegen.ll"));
        return path;
    }

    internal static bool NeedsInitialization(string objectPath)
    {
        using var stream = File.OpenRead(objectPath);
        using var pe = new PEReader(stream);
        var headers = pe.PEHeaders;
        if (!headers.IsCoffOnly || headers.CoffHeader.Machine != Machine.Amd64)
            throw new InvalidOperationException("CPU 初始化检测需要 LLVM 生成的 x64 COFF 对象。");
        var image = pe.GetEntireImage().GetContent().AsSpan();
        var table = headers.CoffHeader.PointerToSymbolTable;
        var count = headers.CoffHeader.NumberOfSymbols;
        for (var index = 0; index < count;)
        {
            var symbol = image.Slice(checked(table + index * 18), 18);
            // Only undefined external references require a runtime helper. Skip COFF auxiliary records.
            if (symbol[16] == 2 && BinaryPrimitives.ReadInt16LittleEndian(symbol[12..]) == 0 &&
                BinaryPrimitives.ReadUInt32LittleEndian(symbol[8..]) == 0)
            {
                var name = symbol[..8];
                if (BinaryPrimitives.ReadInt32LittleEndian(name) == 0)
                    name = image[checked(table + count * 18 + BinaryPrimitives.ReadInt32LittleEndian(name[4..]))..];
                var end = name.IndexOf((byte)0);
                if (end >= 0) name = name[..end];
                if (name.SequenceEqual("memcpy"u8) || name.SequenceEqual("memmove"u8) || name.SequenceEqual("memset"u8) || name.SequenceEqual("memcmp"u8))
                    return true;
            }
            index += 1 + symbol[17];
        }
        return false;
    }
}

using System.Buffers.Binary;
using System.Reflection.PortableExecutable;
using System.Runtime.InteropServices;
using System.Text;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class FunctionSectionTests
{
    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Functions_have_separate_coff_sections_and_existing_comdats_are_preserved(bool optimize)
    {
        const string ir = """
            target triple = "x86_64-pc-windows-msvc"
            $existing = comdat any
            define i32 @existing() comdat { ret i32 11 }
            define internal i32 @helper(i32 %value) noinline {
              %result = add i32 %value, 3
              ret i32 %result
            }
            define i32 @read(i32 %value) {
              %result = call i32 @helper(i32 %value)
              ret i32 %result
            }
            """;
        using var directory = new TestDirectory();
        var path = Path.Combine(directory.Path, "sections.obj");
        var snapshot = Path.Combine(directory.Path, "sections.ll");
        NativeLlvm.EmitObject(ir, path, optimize, codegenIrPath: snapshot);
        using var pe = new PEReader(File.OpenRead(path));
        var functions = Functions(pe);
        Assert.Equal(3, functions.Count);
        Assert.Equal(3, functions.Select(f => f.Section).Distinct().Count());
        foreach (var function in functions)
        {
            var section = pe.PEHeaders.SectionHeaders[function.Section - 1];
            Assert.True(section.SectionCharacteristics.HasFlag(SectionCharacteristics.LinkerComdat));
            Assert.Equal(0, function.Offset);
            Assert.True(section.SizeOfRawData > 0);
        }
        var text = File.ReadAllText(snapshot);
        Assert.Contains("$existing = comdat any", text);
        Assert.Contains("$helper = comdat nodeduplicate", text);
        Assert.Contains("$read = comdat nodeduplicate", text);
    }

    [WindowsTheory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task Unreferenced_functions_do_not_retain_heap_imports_or_grow_linked_code(bool optimize, bool library)
    {
        const string source = """
            using System.Runtime.CompilerServices;
            static class Program
            {
                public static int Read(int value) => Keep(value);
                [MethodImpl(MethodImplOptions.NoInlining)]
                static int Keep(int value) => unchecked(value * 17 + 3);
                static int Main() => Read(2);
                // Dead methods still receive full language and safety checking.
                DEAD
            }
            """;
        using var directory = new TestDirectory();
        var outputs = new List<string>();
        foreach (var dead in new[] { "", "public static int Unused(int value) => new int[value].Length;" })
        {
            var input = new SourceFile("trimming.sp", source.Replace("DEAD", dead));
            var compilation = library ? Compilation.CreateLibrary(input) : Compilation.Create(input);
            Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
            var path = Path.Combine(directory.Path, outputs.Count.ToString(), library ? "trim.dll" : "trim.exe");
            if (library)
            {
                await NativeBuild.BuildLibraryAsync(compilation, path, [new("read", "Program.Read")], optimize);
                var handle = NativeLibrary.Load(path);
                try { Assert.Equal(37, Marshal.GetDelegateForFunctionPointer<Read>(NativeLibrary.GetExport(handle, "read"))(2)); }
                finally { NativeLibrary.Free(handle); }
            }
            else
            {
                await NativeBuild.BuildAsync(compilation, path, optimize);
                Assert.Equal(37, (await ProcessRunner.RunAsync(path, [], TimeSpan.FromSeconds(5))).ExitCode);
            }
            var image = Encoding.ASCII.GetString(File.ReadAllBytes(path));
            Assert.DoesNotContain("HeapAlloc", image);
            Assert.DoesNotContain("HeapFree", image);
            Assert.DoesNotContain("GetProcessHeap", image);
            if (dead.Length != 0 && !optimize)
                Assert.Contains("HeapAlloc", Encoding.ASCII.GetString(File.ReadAllBytes(Path.ChangeExtension(path, ".obj"))));
            outputs.Add(path);
        }
        using var first = new PEReader(File.OpenRead(outputs[0]));
        using var second = new PEReader(File.OpenRead(outputs[1]));
        byte[] Code(PEReader pe)
        {
            var section = pe.PEHeaders.SectionHeaders.Single(s => s.Name == ".text");
            return pe.GetSectionData(section.VirtualAddress).GetContent(0, section.VirtualSize).ToArray();
        }
        Assert.Equal(Code(first), Code(second));
        Assert.Equal(new FileInfo(outputs[0]).Length, new FileInfo(outputs[1]).Length);
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Same_named_internal_comdats_in_different_objects_do_not_collide(bool optimize)
    {
        using var directory = new TestDirectory();
        var paths = new List<string>();
        foreach (var (name, value) in new[] { ("left", 7), ("right", 11) })
        {
            var ir = $$"""
                target triple = "x86_64-pc-windows-msvc"
                define internal i32 @same(i32 %value) noinline {
                  %result = add i32 %value, {{value}}
                  ret i32 %result
                }
                define i32 @{{name}}(i32 %value) {
                  %result = call i32 @same(i32 %value)
                  ret i32 %result
                }
                """;
            var path = Path.Combine(directory.Path, name + ".obj");
            NativeLlvm.EmitObject(ir, path, optimize);
            using (var pe = new PEReader(File.OpenRead(path))) Assert.Contains(Functions(pe), f => f.Name == "same");
            paths.Add(path);
        }
        var library = Path.Combine(directory.Path, "joined.dll");
        var toolchain = NativeToolchain.Discover();
        var result = await ProcessRunner.RunAsync(toolchain.LinkerPath,
            ["/nologo", "/dll", "/noentry", "/nodefaultlib", "/machine:x64", "/opt:ref", "/opt:icf", $"/out:{library}",
                "/export:left", "/export:right", .. paths]);
        Assert.Equal(0, result.ExitCode);
        var handle = NativeLibrary.Load(library);
        try
        {
            Assert.Equal(7, Marshal.GetDelegateForFunctionPointer<Read>(NativeLibrary.GetExport(handle, "left"))(0));
            Assert.Equal(11, Marshal.GetDelegateForFunctionPointer<Read>(NativeLibrary.GetExport(handle, "right"))(0));
        }
        finally { NativeLibrary.Free(handle); }
    }

    private static List<(string Name, int Section, int Offset)> Functions(PEReader pe)
    {
        var header = pe.PEHeaders.CoffHeader;
        var image = pe.GetEntireImage().GetContent().AsSpan();
        var result = new List<(string, int, int)>();
        for (var index = 0; index < header.NumberOfSymbols;)
        {
            var symbol = image.Slice(header.PointerToSymbolTable + index * 18, 18);
            var section = BinaryPrimitives.ReadInt16LittleEndian(symbol[12..]);
            if (section > 0 && (BinaryPrimitives.ReadUInt16LittleEndian(symbol[14..]) & 0x20) != 0)
            {
                var name = symbol[..8];
                if (BinaryPrimitives.ReadInt32LittleEndian(name) == 0)
                    name = image[(header.PointerToSymbolTable + header.NumberOfSymbols * 18 + BinaryPrimitives.ReadInt32LittleEndian(name[4..]))..];
                var end = name.IndexOf((byte)0);
                if (end >= 0) name = name[..end];
                result.Add((Encoding.UTF8.GetString(name), section, BinaryPrimitives.ReadInt32LittleEndian(symbol[8..])));
            }
            index += 1 + symbol[17];
        }
        return result;
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Read(int value);
}

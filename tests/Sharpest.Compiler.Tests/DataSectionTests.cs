using System.Reflection.PortableExecutable;
using System.Runtime.InteropServices;
using System.Text;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class DataSectionTests
{
    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Local_data_has_independent_sections_without_rewriting_existing_groups_or_storage(bool optimize)
    {
        const string ir = """
            target triple = "x86_64-pc-windows-msvc"
            $existing = comdat any
            @existing = internal global i32 11, comdat, align 4
            @bytes = private unnamed_addr constant [4 x i8] c"live", align 16
            @ints = private unnamed_addr constant [4 x i32] [i32 3, i32 7, i32 11, i32 19], align 32
            @state = private global i32 1, align 4
            @pinned = internal global i32 3, section ".pinned", align 4
            @external = external global i32
            @llvm.used = appending global [1 x ptr] [ptr @pinned], section "llvm.metadata"
            define i32 @read(i32 %index) {
              %ip = getelementptr [4 x i32], ptr @ints, i32 0, i32 %index
              %i = load volatile i32, ptr %ip, align 4
              %b = load volatile i8, ptr @bytes, align 16
              %s = load volatile i32, ptr @state, align 4
              %e = load volatile i32, ptr @existing, align 4
              %p = load volatile i32, ptr @pinned, align 4
              %x = load volatile i32, ptr @external, align 4
              ret i32 %i
            }
            """;
        using var directory = new TestDirectory();
        var path = Path.Combine(directory.Path, "sections.obj");
        var snapshot = Path.Combine(directory.Path, "sections.ll");
        NativeLlvm.EmitObject(ir, path, optimize, codegenIrPath: snapshot);
        using var pe = new PEReader(File.OpenRead(path));
        var data = pe.PEHeaders.SectionHeaders.Where(s => s.Name == ".rdata").ToArray();
        Assert.Equal(2, data.Length);
        Assert.All(data, s => Assert.True(s.SectionCharacteristics.HasFlag(SectionCharacteristics.LinkerComdat)));
        Assert.Contains(data, s => s.SizeOfRawData == 4 && s.SectionCharacteristics.HasFlag(SectionCharacteristics.Align16Bytes));
        Assert.Contains(data, s => s.SizeOfRawData == 16 && s.SectionCharacteristics.HasFlag(SectionCharacteristics.Align32Bytes));
        Assert.Equal(2, pe.PEHeaders.SectionHeaders.Count(s => s.Name == ".data" && s.SectionCharacteristics.HasFlag(SectionCharacteristics.LinkerComdat)));
        Assert.False(pe.PEHeaders.SectionHeaders.Single(s => s.Name == ".pinned").SectionCharacteristics.HasFlag(SectionCharacteristics.LinkerComdat));
        var text = File.ReadAllText(snapshot);
        Assert.Contains("$existing = comdat any", text);
        Assert.Contains("@bytes = internal unnamed_addr constant [4 x i8] c\"live\", comdat, align 16", text);
        Assert.Contains("@state = internal global i32 1, comdat, align 4", text);
        Assert.Contains("@external = external global i32", text);
        Assert.Contains("@llvm.used = appending global", text);
        Assert.DoesNotContain("$llvm.used", text);
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Linker_discards_dead_data_but_keeps_live_and_shared_relocations(bool optimize)
    {
        using var directory = new TestDirectory();
        var sizes = new List<(long File, int Data, int Image)>();
        foreach (var dead in new[] { "", new string('z', 8192) })
        {
            var ir = $$"""
                target triple = "x86_64-pc-windows-msvc"
                @values = private unnamed_addr constant [4 x i32] [i32 3, i32 7, i32 11, i32 19], align 16
                @text = private unnamed_addr constant [4 x i8] c"live", align 1
                define i32 @read(i32 %index) {
                  %p = getelementptr [4 x i32], ptr @values, i32 0, i32 %index
                  %v = load i32, ptr %p, align 4
                  %t = getelementptr [4 x i8], ptr @text, i32 0, i32 %index
                  %b = load i8, ptr %t, align 1
                  %c = zext i8 %b to i32
                  %r = add i32 %v, %c
                  ret i32 %r
                }
                define i32 @shared(i32 %index) {
                  %p = getelementptr [4 x i32], ptr @values, i32 0, i32 %index
                  %v = load i32, ptr %p, align 4
                  ret i32 %v
                }
                """;
            if (dead.Length != 0)
                ir += $$"""

                    @dead = private unnamed_addr constant [8192 x i8] c"{{dead}}", align 32
                    define i32 @unused(i32 %index) {
                      %p = getelementptr [8192 x i8], ptr @dead, i32 0, i32 %index
                      %v = load i8, ptr %p, align 1
                      %r = zext i8 %v to i32
                      ret i32 %r
                    }
                    """;
            var obj = Path.Combine(directory.Path, sizes.Count + ".obj");
            NativeLlvm.EmitObject(ir, obj, optimize);
            if (dead.Length != 0) Assert.Contains(dead, Encoding.ASCII.GetString(File.ReadAllBytes(obj)));
            var path = await Link(directory.Path, "trim" + sizes.Count, [obj], ["read", "shared"]);
            Assert.DoesNotContain(new string('z', 64), Encoding.ASCII.GetString(File.ReadAllBytes(path)));
            var handle = NativeLibrary.Load(path);
            try
            {
                var read = Marshal.GetDelegateForFunctionPointer<Read>(NativeLibrary.GetExport(handle, "read"));
                var shared = Marshal.GetDelegateForFunctionPointer<Read>(NativeLibrary.GetExport(handle, "shared"));
                int[] values = [3, 7, 11, 19];
                for (var index = 0; index < values.Length; index++)
                {
                    Assert.Equal(values[index] + "live"[index], read(index));
                    Assert.Equal(values[index], shared(index));
                }
            }
            finally { NativeLibrary.Free(handle); }
            using var pe = new PEReader(File.OpenRead(path));
            sizes.Add((new FileInfo(path).Length, pe.PEHeaders.SectionHeaders.Single(s => s.Name == ".rdata").VirtualSize,
                pe.PEHeaders.PEHeader!.SizeOfImage));
        }
        Assert.Equal(sizes[0], sizes[1]);
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Same_named_mutable_globals_in_different_objects_remain_distinct(bool optimize)
    {
        using var directory = new TestDirectory();
        var objects = new List<string>();
        foreach (var (name, initial) in new[] { ("left", 7), ("right", 11) })
        {
            var ir = $$"""
                target triple = "x86_64-pc-windows-msvc"
                @same = private global i32 {{initial}}, align 4
                define i32 @{{name}}(i32 %step) {
                  %old = load i32, ptr @same, align 4
                  %next = add i32 %old, %step
                  store i32 %next, ptr @same, align 4
                  ret i32 %next
                }
                """;
            var obj = Path.Combine(directory.Path, name + ".obj");
            NativeLlvm.EmitObject(ir, obj, optimize);
            objects.Add(obj);
        }
        var path = await Link(directory.Path, "joined", objects, ["left", "right"]);
        var handle = NativeLibrary.Load(path);
        try
        {
            var left = Marshal.GetDelegateForFunctionPointer<Read>(NativeLibrary.GetExport(handle, "left"));
            var right = Marshal.GetDelegateForFunctionPointer<Read>(NativeLibrary.GetExport(handle, "right"));
            Assert.Equal(9, left(2));
            Assert.Equal(14, right(3));
            Assert.Equal(13, left(4));
            Assert.Equal(14, right(0));
        }
        finally { NativeLibrary.Free(handle); }
    }

    [WindowsTheory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task Language_literals_static_views_formatting_and_zero_size_storage_remain_usable(bool optimize, bool library)
    {
        const string source = """
            using System;
            struct Empty { }
            static class Program {
                public static int Read(int index) {
                    ReadOnlySpan<int> data = [3,7,11,19];
                    string text = "live";
                    string flag = $"{index==1}";
                    Empty[] units = new Empty[3];
                    return data[index]+text.AsBytes()[index]+flag.AsBytes()[0]+units.Length;
                }
                static int Main()=>Read(1);
            }
            """;
        var input = new SourceFile("data.sp", source);
        var compilation = library ? Compilation.CreateLibrary(input) : Compilation.Create(input);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var path = Path.Combine(directory.Path, library ? "data.dll" : "data.exe");
        if (library)
        {
            await NativeBuild.BuildLibraryAsync(compilation, path, [new("read", "Program.Read")], optimize);
            var handle = NativeLibrary.Load(path);
            try
            {
                var read = Marshal.GetDelegateForFunctionPointer<Read>(NativeLibrary.GetExport(handle, "read"));
                int[] expected = [184,199,202,193];
                for (var index = 0; index < expected.Length; index++) Assert.Equal(expected[index], read(index));
            }
            finally { NativeLibrary.Free(handle); }
        }
        else
        {
            await NativeBuild.BuildAsync(compilation, path, optimize);
            Assert.Equal(199, (await ProcessRunner.RunAsync(path, [], TimeSpan.FromSeconds(5))).ExitCode);
        }
        if (!optimize)
            Assert.Contains("@sharpest_zst = internal global i8 0, comdat, align 1", File.ReadAllText(Path.ChangeExtension(path, ".codegen.ll")));
    }

    private static async Task<string> Link(string directory, string name, IEnumerable<string> objects, IEnumerable<string> exports)
    {
        var path = Path.Combine(directory, name + ".dll");
        var toolchain = NativeToolchain.Discover();
        var result = await ProcessRunner.RunAsync(toolchain.LinkerPath,
            ["/nologo", "/dll", "/noentry", "/nodefaultlib", "/machine:x64", "/opt:ref", "/opt:icf", $"/out:{path}",
                .. exports.Select(e => "/export:" + e), .. objects]);
        Assert.True(result.ExitCode == 0, result.StandardOutput + result.StandardError);
        return path;
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Read(int value);
}

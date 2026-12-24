using System.Reflection.PortableExecutable;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics.X86;
using System.Text.RegularExpressions;
using Sharpest.MemoryPrimitives;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class CpuStartupTests
{
    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Unused_intrinsic_declarations_do_not_add_startup(bool optimize)
    {
        using var directory = new TestDirectory();
        var path = Path.Combine(directory.Path, "unused.obj");
        NativeLlvm.EmitObject("""
            target triple = "x86_64-pc-windows-msvc"
            declare ptr @memcpy(ptr, ptr, i64)
            declare void @llvm.memset.p0.i64(ptr, i8, i64, i1 immarg)
            define i32 @run() { ret i32 17 }
            """, path, optimize);
        Assert.False(NativeCpuStartup.NeedsInitialization(path));
        Assert.Null(NativeCpuStartup.Emit(path, library: true, optimize));
    }

    [WindowsTheory]
    [InlineData(false, "memcpy")]
    [InlineData(false, "memmove")]
    [InlineData(false, "memset")]
    [InlineData(true, "memcpy")]
    [InlineData(true, "memmove")]
    [InlineData(true, "memset")]
    public void Actual_external_memory_references_add_startup(bool optimize, string name)
    {
        using var directory = new TestDirectory();
        var path = Path.Combine(directory.Path, "memory.obj");
        var second = name == "memset" ? "i32 %value" : "ptr %source";
        NativeLlvm.EmitObject($$"""
            target triple = "x86_64-pc-windows-msvc"
            declare ptr @{{name}}(ptr, {{(name == "memset" ? "i32" : "ptr")}}, i64)
            define ptr @run(ptr %destination, {{second}}, i64 %length) {
              %result = call ptr @{{name}}(ptr %destination, {{(name == "memset" ? "i32 %value" : "ptr %source")}}, i64 %length)
              ret ptr %result
            }
            """, path, optimize);
        Assert.True(NativeCpuStartup.NeedsInitialization(path));
        Assert.NotNull(NativeCpuStartup.Emit(path, library: true, optimize));
    }

    [WindowsTheory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task Startup_initializes_once_before_user_code_and_ignores_other_DLL_reasons(bool optimize, bool library)
    {
        using var directory = new TestDirectory();
        var path = Path.Combine(directory.Path, "order.obj");
        NativeLlvm.EmitObject("""
            target triple = "x86_64-pc-windows-msvc"
            @counter = global i32 0
            declare ptr @memcpy(ptr, ptr, i64)
            declare dllimport void @ExitProcess(i32) noreturn
            define i32 @__isa_available_init() {
              %old = load i32, ptr @counter
              %next = add i32 %old, 1
              store i32 %next, ptr @counter
              ret i32 0
            }
            define i32 @read(i64 %length) {
              %ignored = call ptr @memcpy(ptr null, ptr null, i64 %length) nobuiltin
              %value = load i32, ptr @counter
              ret i32 %value
            }
            define void @sharpest_entry() noreturn {
              %value = call i32 @read(i64 0)
              %ok = icmp eq i32 %value, 1
              %exit = select i1 %ok, i32 0, i32 71
              call void @ExitProcess(i32 %exit)
              unreachable
            }
            """, path, optimize);
        var copy = Path.Combine(directory.Path, "copy.obj");
        // A separate copy provider keeps the mock detector independent of libcmt's real detector.
        NativeLlvm.EmitObject("define ptr @memcpy(ptr %d, ptr %s, i64 %n) { ret ptr %d }", copy, optimize);
        var startup = NativeCpuStartup.Emit(path, library, optimize);
        Assert.NotNull(startup);
        var toolchain = NativeToolchain.Discover();
        var output = Path.ChangeExtension(path, library ? ".dll" : ".exe");
        var args = new List<string> { "/nologo", "/machine:x64", "/nodefaultlib", $"/out:{output}", path, copy, startup!, toolchain.Kernel32Path };
        args.AddRange(library ? ["/dll", "/entry:sharpest_dll_entry", "/export:read", "/export:entry=sharpest_dll_entry"]
            : ["/subsystem:console", "/entry:sharpest_runtime_entry"]);
        var linked = await ProcessRunner.RunAsync(toolchain.LinkerPath, args);
        Assert.True(linked.ExitCode == 0, linked.StandardOutput + linked.StandardError);
        if (!library)
        {
            Assert.Equal(0, (await ProcessRunner.RunAsync(output, [])).ExitCode);
            return;
        }
        var module = NativeLibrary.Load(output);
        try
        {
            var read = Marshal.GetDelegateForFunctionPointer<Read>(NativeLibrary.GetExport(module, "read"));
            var entry = Marshal.GetDelegateForFunctionPointer<Entry>(NativeLibrary.GetExport(module, "entry"));
            Assert.Equal(1, read(0));
            foreach (int reason in new[] { 0, 2, 3 }) Assert.Equal(1, entry(0, reason, 0));
            await Task.WhenAll(Enumerable.Range(0, 64).Select(_ => Task.Run(() => Assert.Equal(1, read(0)))));
        }
        finally { NativeLibrary.Free(module); }
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Production_DLL_detects_CPU_before_first_concurrent_exports_and_reloads(bool optimize)
    {
        using var directory = new TestDirectory();
        var source = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "TestInputs/StringAppendKernels.sp"));
        var compilation = Compilation.CreateLibrary(new SourceFile("append.sp", source));
        var build = await NativeBuild.BuildLibraryAsync(compilation, Path.Combine(directory.Path, "production.dll"),
            [new("append", "Sharpest.StringBench.AppendKernels.Append")], optimize);
        using var actualPE = new PEReader(File.OpenRead(build.LibraryPath));
        Assert.NotEqual(0, actualPE.PEHeaders.PEHeader!.AddressOfEntryPoint);
        var toolchain = NativeToolchain.Discover();
        string companion = Path.Combine(directory.Path, "symbols.dll"), map = Path.ChangeExtension(companion, ".map");
        var linked = await ProcessRunner.RunAsync(toolchain.LinkerPath,
            ["/nologo", "/machine:x64", "/dll", "/nodefaultlib", "/entry:sharpest_dll_entry", "/opt:ref", "/opt:icf", "/Brepro",
             $"/out:{companion}", $"/map:{map}", build.ObjectPath, toolchain.Kernel32Path, toolchain.RuntimeLibraryPath!,
             Path.Combine(Path.GetDirectoryName(toolchain.RuntimeLibraryPath!)!, "libvcruntime.lib"),
             Path.ChangeExtension(build.ObjectPath, ".startup.obj"), "/export:append=sharpest_export_append",
             "/export:isa=__isa_available,DATA", "/export:favor=__favor,DATA"]);
        Assert.True(linked.ExitCode == 0, linked.StandardOutput + linked.StandardError);
        using var companionPE = new PEReader(File.OpenRead(companion));
        foreach (string name in new[] { ".text", ".data" })
        {
            var a = actualPE.PEHeaders.SectionHeaders.Single(s => s.Name == name);
            var b = companionPE.PEHeaders.SectionHeaders.Single(s => s.Name == name);
            Assert.Equal(a.VirtualAddress, b.VirtualAddress);
            Assert.Equal(actualPE.GetSectionData(a.VirtualAddress).GetContent().ToArray(), companionPE.GetSectionData(b.VirtualAddress).GetContent().ToArray());
        }
        string mapping = File.ReadAllText(map);
        int Rva(string name) => checked((int)(Convert.ToInt64(Regex.Match(mapping, @"\b" + name + @"\s+([0-9a-fA-F]{16})").Groups[1].Value, 16)
            - (long)actualPE.PEHeaders.PEHeader.ImageBase));
        int isaRva = Rva("__isa_available"), favorRva = Rva("__favor");
        for (int reload = 0; reload < 2; reload++)
        {
            var module = NativeLibrary.Load(build.LibraryPath);
            try
            {
                int isa = Marshal.ReadInt32(module + isaRva), favor = Marshal.ReadInt32(module + favorRva);
                Assert.InRange(isa, 1, 6);
                if (Avx.IsSupported) Assert.True(isa >= 3);
                if (Avx2.IsSupported) Assert.True(isa >= 5);
                int erms = (X86Base.CpuId(7, 0).Ebx & 512) != 0 ? 2 : 0;
                Assert.Equal(erms, favor & 2);
                var append = Marshal.GetDelegateForFunctionPointer<Append>(NativeLibrary.GetExport(module, "append"));
                await Task.WhenAll(Enumerable.Range(0, 64).Select(i => Task.Run(() =>
                    Assert.Equal(StringAppendProbe.Oracle("append", 257, i % 4), append(257, i % 4)))));
                Assert.Equal(isa, Marshal.ReadInt32(module + isaRva));
            }
            finally { NativeLibrary.Free(module); }
        }
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Detected_memory_primitives_preserve_guard_pages_and_overlapping_buffers(bool optimize)
    {
        using var directory = new TestDirectory();
        var path = await Probe.BuildBackendAsync(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "TestInputs/MemoryIntrinsics.ll")),
            Path.Combine(directory.Path, "memory.dll"), optimize);
        var obj = Path.ChangeExtension(path, ".obj");
        var startup = NativeCpuStartup.Emit(obj, library: true, optimize);
        Assert.NotNull(startup);
        var toolchain = NativeToolchain.Discover();
        var linked = await ProcessRunner.RunAsync(toolchain.LinkerPath,
            ["/nologo", "/machine:x64", "/dll", "/nodefaultlib", "/entry:sharpest_dll_entry", $"/out:{path}", obj, startup!,
             toolchain.RuntimeLibraryPath!, Path.Combine(Path.GetDirectoryName(toolchain.RuntimeLibraryPath!)!, "libvcruntime.lib"),
             "/export:fill", "/export:copy", "/export:move"]);
        Assert.True(linked.ExitCode == 0, linked.StandardOutput + linked.StandardError);
        _ = Probe.Run(path);
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Rebuilding_without_helpers_restores_noentry_even_with_old_startup_sidecars(bool optimize)
    {
        using var directory = new TestDirectory();
        string output = Path.Combine(directory.Path, "reuse.dll");
        var allocating = Compilation.CreateLibrary(new SourceFile("text.sp", "static class Api { public static int Run(int n) { string s=default; for(int i=0;i<n;i++) s=s+\"x\"; return s.ByteLength; } }"));
        await NativeBuild.BuildLibraryAsync(allocating, output, [new("run", "Api.Run")], optimize);
        using (var pe = new PEReader(File.OpenRead(output))) Assert.NotEqual(0, pe.PEHeaders.PEHeader!.AddressOfEntryPoint);
        var scalar = Compilation.CreateLibrary(new SourceFile("scalar.sp", "static class Api { public static int Run(int n)=>n+1; }"));
        var build = await NativeBuild.BuildLibraryAsync(scalar, output, [new("run", "Api.Run")], optimize);
        Assert.False(NativeCpuStartup.NeedsInitialization(build.ObjectPath));
        using var rebuilt = new PEReader(File.OpenRead(output));
        Assert.Equal(0, rebuilt.PEHeaders.PEHeader!.AddressOfEntryPoint);
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Read(long length);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Entry(nint module, int reason, nint reserved);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Append(int count, int kind);
}

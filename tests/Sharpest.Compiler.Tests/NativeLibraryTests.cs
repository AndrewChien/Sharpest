using System.Reflection.PortableExecutable;
using System.Runtime.InteropServices;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class NativeLibraryTests
{
    private const string Source = """
        namespace Example;
        struct Pair { public int X; public int Y; }
        static class Api
        {
            public static int Compute(int a, int b, int c, int d, int e, int f)
            {
                Pair value = new() { X = a + c * e, Y = b - d * f };
                return value.X ^ value.Y;
            }
            internal static int Zero() => -17;
            public static void Accept(int value) { int copy = value; }
            private static int Hidden() => 5;
            public static bool Flag(int value) => value != 0;
            public static int Boolean(bool value) => value ? 1 : 0;
            public static Pair Aggregate(Pair value) => value;
        }
        """;

    [Fact]
    public void Library_has_no_implicit_Main_and_executable_still_requires_it()
    {
        var source = new SourceFile("library.cs", Source);
        var library = Compilation.CreateLibrary(source);
        Assert.True(library.Success, string.Join("\n", library.Diagnostics));
        Assert.Null(library.Hir!.EntryPoint);
        Assert.Null(library.Lir!.EntryPoint);
        Assert.Throws<InvalidOperationException>(() => library.Interpret());
        Assert.Throws<InvalidOperationException>(() => library.EmitLlvm());
        Assert.Contains(Compilation.Create(source).Diagnostics, d => d.Code == "SHP1001");
        var ir = library.EmitLibraryLlvm([new("compute", "Example.Api.Compute")]);
        Assert.Contains("define i32 @sharpest_export_compute", ir);
        Assert.DoesNotContain("@sharpest_entry", ir);
    }

    [Theory]
    [InlineData("9bad", "Example.Api.Zero")]
    [InlineData("bad-name", "Example.Api.Zero")]
    [InlineData("name /export:Injected", "Example.Api.Zero")]
    [InlineData("名字", "Example.Api.Zero")]
    [InlineData("", "Example.Api.Zero")]
    [InlineData("valid", "Example.Api.Missing")]
    [InlineData("valid", "Example.Api.Hidden")]
    [InlineData("valid", "Example.Api.Flag")]
    [InlineData("valid", "Example.Api.Boolean")]
    [InlineData("valid", "Example.Api.Aggregate")]
    public void Export_contract_is_validated(string name, string function)
    {
        var library = Compilation.CreateLibrary(new SourceFile("library.cs", Source));
        Assert.Throws<ArgumentException>(() => library.EmitLibraryLlvm([new(name, function)]));
    }

    [Fact]
    public async Task Invalid_exports_do_not_write_outputs()
    {
        var library = Compilation.CreateLibrary(new SourceFile("library.cs", Source));
        Assert.Throws<ArgumentException>(() => library.EmitLibraryLlvm([]));
        Assert.Throws<ArgumentException>(() => library.EmitLibraryLlvm([
            new("same", "Example.Api.Zero"), new("same", "Example.Api.Zero")]));
        using var directory = new TestDirectory();
        var output = Path.Combine(directory.Path, "absent", "invalid.dll");
        await Assert.ThrowsAsync<ArgumentException>(() => NativeBuild.BuildLibraryAsync(library, output, []));
        Assert.False(Directory.Exists(Path.GetDirectoryName(output)));
    }

    [Fact]
    public void Library_checks_bodies_even_without_Main()
    {
        var library = Compilation.CreateLibrary(new SourceFile("bad.cs", "static class Api { public static int Read() { int x; return x; } }"));
        Assert.False(library.Success);
        Assert.NotEmpty(library.Diagnostics);
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Native_exports_use_x64_C_ABI_and_preserve_signed_values(bool optimize)
    {
        var library = Compilation.CreateLibrary(new SourceFile("library.cs", Source));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildLibraryAsync(library, Path.Combine(directory.Path, "sample.dll"),
            [new("compute", "Example.Api.Compute"), new("zero", "Example.Api.Zero"), new("accept", "Example.Api.Accept")], optimize);
        using (var stream = File.OpenRead(build.LibraryPath))
        using (var pe = new PEReader(stream))
        {
            Assert.False(pe.HasMetadata);
            Assert.Null(pe.PEHeaders.CorHeader);
            Assert.Equal(Machine.Amd64, pe.PEHeaders.CoffHeader.Machine);
            Assert.True(pe.PEHeaders.CoffHeader.Characteristics.HasFlag(Characteristics.Dll));
            Assert.Equal(0, pe.PEHeaders.PEHeader!.AddressOfEntryPoint);
        }
        var handle = NativeLibrary.Load(build.LibraryPath);
        try
        {
            var compute = Marshal.GetDelegateForFunctionPointer<Compute>(NativeLibrary.GetExport(handle, "compute"));
            Assert.Equal(((-7 + 11 * 17) ^ (3 - -13 * 19)), compute(-7, 3, 11, -13, 17, 19));
            Assert.Equal((int.MinValue ^ int.MaxValue), compute(int.MinValue, int.MaxValue, 0, 0, 0, 0));
            var zero = Marshal.GetDelegateForFunctionPointer<Zero>(NativeLibrary.GetExport(handle, "zero"));
            Assert.Equal(-17, zero());
            var accept = Marshal.GetDelegateForFunctionPointer<Accept>(NativeLibrary.GetExport(handle, "accept"));
            accept(int.MinValue);
            Assert.False(NativeLibrary.TryGetExport(handle, "sharpest_entry", out _));
            Assert.False(NativeLibrary.TryGetExport(handle, "Hidden", out _));
        }
        finally { NativeLibrary.Free(handle); }
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Compute(int a, int b, int c, int d, int e, int f);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Zero();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void Accept(int value);
}

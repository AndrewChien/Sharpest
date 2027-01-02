using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class NativeStructExportTests
{
    private const string Imports = "using System;using System.Runtime.InteropServices;";

    [Theory]
    [InlineData("byte", "i8", 1)]
    [InlineData("sbyte", "i8", 1)]
    [InlineData("short", "i16", 2)]
    [InlineData("ushort", "i16", 2)]
    [InlineData("char", "i16", 2)]
    [InlineData("int", "i32", 4)]
    [InlineData("uint", "i32", 4)]
    [InlineData("long", "i64", 8)]
    [InlineData("ulong", "i64", 8)]
    [InlineData("nint", "i64", 8)]
    [InlineData("nuint", "i64", 8)]
    [InlineData("float", "float", 4)]
    [InlineData("double", "double", 8)]
    public void Sequential_fields_use_natural_offsets_tail_padding_and_original_reference_storage(string type, string llvm, int alignment)
    {
        var compilation = Compilation.CreateLibrary(new SourceFile("layout.sp", Imports + $$"""
            [StructLayout(LayoutKind.Sequential)]
            struct S { public byte First; public {{type}} Value; public byte Last; }
            static class Api {
                public static void Exchange(in S input,ref S target,out S previous) {previous=target;target=input;}
                public static int Copy(ReadOnlySpan<S> source,Span<S> destination) {
                    source.CopyTo(destination);return source.Length;
                }
            }
            """));
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        var symbol = Assert.Single(compilation.Hir!.Types, type => type.Name == "S");
        Assert.True(symbol.HasSequentialNativeLayout);
        Assert.True(symbol.IsCopy);
        var layout = TargetLayout.Get(symbol);
        var size = alignment == 1 ? 3 : alignment * 3;
        Assert.Equal(size, layout.Size);
        Assert.Equal(alignment, layout.Alignment);
        Assert.Equal(new[] { 0, alignment, alignment * 2 }, layout.Fields.Select(field => field.Offset));
        Assert.Null(layout.Niche);
        var ir = compilation.EmitLibraryLlvm([new("exchange", "Api.Exchange"), new("copy", "Api.Copy")]);
        Assert.Contains($"%t{symbol.Id} = type {{ i8, {llvm}, i8 }}", ir);
        var wrapper = ir[ir.IndexOf("define void @sharpest_export_exchange", StringComparison.Ordinal)..];
        Assert.Contains("(ptr %a0, ptr %a1, ptr %a2)", wrapper);
        Assert.Contains($"%a2_output = alloca %t{symbol.Id}, align {alignment}", wrapper);
        Assert.Contains($"store %t{symbol.Id} %a2_value, ptr %a2, align {alignment}", wrapper);
        Assert.Contains("(ptr %a0, ptr %a1, ptr %a2_output)", wrapper);
        Assert.Contains($"%a0_range_bytes = add i64 0, {size}", wrapper);
        Assert.Contains($"%a0_range_bytes = mul i64 %a0_range_length, {size}", wrapper);
        Assert.Contains($"and i64 %a0_address, {alignment - 1}", wrapper);
        Assert.Contains("%a0_a1_overlap", wrapper);
        Assert.DoesNotContain("%a0_output", wrapper);
        Assert.DoesNotContain("%a1_output", wrapper);
        Assert.DoesNotContain("@HeapAlloc", ir);
    }

    [Theory]
    [InlineData("using System.Runtime.InteropServices;", "StructLayout(LayoutKind.Sequential)")]
    [InlineData("using System.Runtime.InteropServices;", "StructLayoutAttribute(LayoutKind.Sequential)")]
    [InlineData("", "System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)")]
    [InlineData("", "global::System.Runtime.InteropServices.StructLayoutAttribute(global::System.Runtime.InteropServices.LayoutKind.Sequential)")]
    [InlineData("using Interop=System.Runtime.InteropServices;", "Interop.StructLayout(Interop.LayoutKind.Sequential)")]
    public void Framework_names_and_aliases_bind_explicit_layout(string imports, string attribute)
    {
        var compilation = Compilation.CreateLibrary(new SourceFile("names.sp",
            imports + "[" + attribute + "]struct S{private long Value;public const int Version=1;}"));
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        var symbol = Assert.Single(compilation.Hir!.Types);
        Assert.True(symbol.HasSequentialNativeLayout);
        Assert.Equal(8, TargetLayout.Get(symbol).Size);
    }

    [Fact]
    public void Global_namespace_aliases_apply_across_layout_declarations_without_importing_metadata_types()
    {
        var compilation = Compilation.CreateLibrary(
            new("global.sp", "global using Interop=System.Runtime.InteropServices;"),
            new("layout.sp", "[Interop.StructLayout(Interop.LayoutKind.Sequential)]struct S{public int Value;}"));
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        Assert.True(Assert.Single(compilation.Hir!.Types).HasSequentialNativeLayout);
        foreach (var target in new[] { "StructLayoutAttribute", "LayoutKind" })
        {
            var invalid = Compilation.CreateLibrary(new SourceFile("alias.sp",
                "using Alias=System.Runtime.InteropServices." + target + ";struct S{public int Value;}"));
            Assert.Contains(invalid.Diagnostics, diagnostic => diagnostic.Code == "SHP0002");
        }
    }

    [Fact]
    public void Forward_nested_and_readonly_structs_have_stable_recursive_layout()
    {
        var compilation = Compilation.CreateLibrary(new SourceFile("nested.sp", Imports + """
            [StructLayout(LayoutKind.Sequential)]struct Outer{public byte First;public Inner Inner;public short Last;}
            [StructLayout(LayoutKind.Sequential)]readonly struct Inner{public readonly ushort Tag;public readonly E Value;}
            enum E:ulong{Zero}
            """));
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        var outer = compilation.Hir!.Types.Single(type => type.Name == "Outer");
        var inner = compilation.Hir.Types.Single(type => type.Name == "Inner");
        Assert.True(outer.HasSequentialNativeLayout);
        Assert.True(inner.HasSequentialNativeLayout);
        Assert.Equal(16, TargetLayout.Get(inner).Size);
        Assert.Equal(32, TargetLayout.Get(outer).Size);
        Assert.Equal(new[] { 0, 8, 24 }, TargetLayout.Get(outer).Fields.Select(field => field.Offset));
    }

    [Theory]
    [InlineData("StructLayout()")]
    [InlineData("StructLayout(LayoutKind.Auto)")]
    [InlineData("StructLayout(LayoutKind.Explicit)")]
    [InlineData("StructLayout(LayoutKind.Sequential,Pack=1)")]
    [InlineData("StructLayout(LayoutKind.Sequential,Pack=8)")]
    [InlineData("StructLayout(LayoutKind.Sequential,Size=32)")]
    [InlineData("StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)")]
    [InlineData("StructLayout(0)")]
    [InlineData("StructLayout(layoutKind:LayoutKind.Sequential)")]
    [InlineData("StructLayout(LayoutKind.Sequential),StructLayout(LayoutKind.Sequential)")]
    [InlineData("type:StructLayout(LayoutKind.Sequential)")]
    public void Unsupported_layout_options_are_diagnosed_on_unused_structs(string attribute)
    {
        var compilation = Compilation.CreateLibrary(new SourceFile("invalid.sp",
            Imports + "[" + attribute + "]struct S{public int Value;}"));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == "SHP3073");
    }

    [Theory]
    [InlineData("class S{public int Value;}")]
    [InlineData("interface S{}")]
    [InlineData("ref struct S{public int Value;}")]
    [InlineData("struct S<T>{public T Value;}")]
    [InlineData("struct S{}")]
    [InlineData("struct S{public bool Value;}")]
    [InlineData("struct S{public int? Value;}")]
    [InlineData("struct S{public string Value;}")]
    [InlineData("struct S{public int[] Value;}")]
    [InlineData("struct S{public int Value{get;set;}}")]
    [InlineData("struct S{public Nested Value;}struct Nested{public int Value;}")]
    public void Native_layout_requires_nonempty_explicit_fields_with_supported_storage(string declaration)
    {
        var compilation = Compilation.CreateLibrary(new SourceFile("invalid.sp",
            Imports + "[StructLayout(LayoutKind.Sequential)]" + declaration));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == "SHP3073");
    }

    [Theory]
    [InlineData("class StructLayout{}")]
    [InlineData("class StructLayoutAttribute{}")]
    [InlineData("enum LayoutKind{Sequential}")]
    public void Forward_source_names_cannot_impersonate_framework_layout_contracts(string shadow)
    {
        var compilation = Compilation.CreateLibrary(new SourceFile("shadow.sp", Imports +
            "namespace N{[StructLayout(LayoutKind.Sequential)]struct S{public int Value;}" + shadow + "}"));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code is "SHP0002" or "SHP3073");
    }

    [Fact]
    public void Fully_qualified_layout_escapes_shadowing_but_unimported_and_unknown_attributes_still_fail()
    {
        var valid = Compilation.CreateLibrary(new SourceFile("qualified.sp", """
            namespace N {
                [global::System.Runtime.InteropServices.StructLayout(global::System.Runtime.InteropServices.LayoutKind.Sequential)]
                struct S {public int Value;}
                class StructLayout {}
                enum LayoutKind {Sequential}
            }
            """));
        Assert.True(valid.Success, string.Join(Environment.NewLine, valid.Diagnostics));
        foreach (var source in new[] {
            "[StructLayout(LayoutKind.Sequential)]struct S{public int Value;}",
            "[Other]class S{}",
            "[Other]interface S{}"
        })
        {
            var invalid = Compilation.CreateLibrary(new SourceFile("invalid.sp", source));
            Assert.Contains(invalid.Diagnostics, diagnostic => diagnostic.Code == "SHP0002");
        }
    }

    [Fact]
    public void Partial_methods_do_not_change_layout_order_but_fields_in_multiple_parts_are_rejected()
    {
        SourceFile fields = new("fields.sp", "partial struct S{public byte First;public long Value;public byte Last;}");
        SourceFile methods = new("methods.sp", Imports +
            "[StructLayout(LayoutKind.Sequential)]partial struct S{public long Read()=>Value;}");
        foreach (var sources in new[] { new[] { fields, methods }, new[] { methods, fields } })
        {
            var compilation = Compilation.CreateLibrary(sources);
            Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
            var symbol = Assert.Single(compilation.Hir!.Types);
            Assert.True(symbol.HasSequentialNativeLayout);
            Assert.Equal(new[] { 0, 8, 16 }, TargetLayout.Get(symbol).Fields.Select(field => field.Offset));
            Assert.Equal(24, TargetLayout.Get(symbol).Size);
        }
        var invalid = Compilation.CreateLibrary(fields,
            new("other.sp", Imports + "[StructLayout(LayoutKind.Sequential)]partial struct S{public long Extra;}"));
        Assert.Contains(invalid.Diagnostics, diagnostic => diagnostic.Code == "SHP3073");
    }

    [Theory]
    [InlineData("public static S Run(S value)=>value;")]
    [InlineData("public static S Run(in S value)=>value;")]
    [InlineData("public static ref S Run(ref S value)=>ref value;")]
    [InlineData("public static void Run(S[] values){}")]
    [InlineData("public static void Run(in S? value){}")]
    public void Annotated_structs_do_not_gain_unimplemented_byvalue_return_or_owned_abis(string method)
    {
        var compilation = Compilation.CreateLibrary(new SourceFile("invalid.sp", Imports +
            "[StructLayout(LayoutKind.Sequential)]struct S{public int Value;}static class Api{" + method + "}"));
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        Assert.Throws<ArgumentException>(() => compilation.EmitLibraryLlvm([new("run", "Api.Run")]));
    }

    [Theory]
    [InlineData("void Read(in S value)")]
    [InlineData("void Read(out S value)")]
    [InlineData("void Read(ReadOnlySpan<S> values)")]
    [InlineData("S Read()")]
    public void Imports_still_require_their_own_struct_bridge(string declaration)
    {
        var compilation = Compilation.CreateLibrary(new SourceFile("invalid.sp", Imports + $$"""
            [StructLayout(LayoutKind.Sequential)]struct S{public int Value;}
            static class Api{[DllImport("fixture.dll")]public static extern {{declaration}};}
            """));
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == "SHP3072");
    }

    [WindowsTheory]
    [InlineData(true)]
    public async Task Rust_consumer_checks_nested_struct_fields_slices_and_reference_guards(bool optimize)
    {
        var sourceRoot = Path.Combine(AppContext.BaseDirectory, "TestInputs", "NativeStructs");
        var source = await File.ReadAllTextAsync(Path.Combine(sourceRoot, "Api.sp"));
        var entry = """
            using Sharpest.Native;
            static class Program {
                static int Main() {
                    Packet input=new(){Header=new(){Version=3,Kind=(WireKind)60000,Count=4000000000u},Stamp=5000000000L};
                    Packet target=new(){Stamp=7};
                    Api.Exchange(in input,ref target,out Packet previous);
                    if(target.Stamp!=5000000000L || previous.Stamp!=7)return 1;
                    Packet[] source={input,target};Packet[] destination={default,default};
                    if(Api.Copy(source,destination,out Packet last)!=2 || last.Header.Kind!=(WireKind)60000)return 2;
                    return Api.Shared(in source[0],in source[0].Stamp,source)==15000000000L ? 0 : 3;
                }
            }
            """;
        var compilation = Compilation.Create(new SourceFile("api.sp", source), new SourceFile("entry.sp", entry));
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        var interpreted = compilation.InterpretWithResources();
        Assert.Equal(0, interpreted.ExitCode);
        Assert.Equal(interpreted.AllocationCount, interpreted.DropCount);
        using var directory = new TestDirectory();
        var exports = new[] { "Exchange", "Copy", "Shared", "Narrow", "Write", "PacketSize" }
            .Select(name => new NativeExport(name == "PacketSize" ? "packet_size" : name.ToLowerInvariant(), "Sharpest.Native.Api." + name)).ToArray();
        await NativeBuild.BuildLibraryAsync(compilation, Path.Combine(directory.Path, "native_structs.dll"), exports, optimize)
            .WaitAsync(TimeSpan.FromSeconds(30));
        var rustFile = Path.Combine(directory.Path, "consumer.rs");
        File.Copy(Path.Combine(sourceRoot, "consumer.rs"), rustFile);
        var executable = Path.Combine(directory.Path, "consumer.exe");
        var build = await ProcessRunner.RunAsync("rustc",
            ["--edition=2021", "-C", "opt-level=1", "-C", "panic=abort", "-L", "native=" + directory.Path, rustFile, "-o", executable],
            TimeSpan.FromSeconds(25));
        Assert.True(build.ExitCode == 0, build.StandardOutput + build.StandardError);
        var result = await ProcessRunner.RunAsync(executable, [], TimeSpan.FromSeconds(5));
        Assert.True(result.ExitCode == 0, result.StandardOutput + result.StandardError);
        Assert.Equal("ok", result.StandardOutput.Trim());
        foreach (var mode in new[] { "null-in", "null-ref", "null-out", "unaligned-in", "unaligned-ref", "unaligned-out",
            "ref-in", "nested-overlap", "view-overlap", "wrap-ref", "wrap-view", "late-null-out" })
        {
            var rejected = await ProcessRunner.RunAsync(executable, [mode], TimeSpan.FromSeconds(5));
            Assert.True(rejected.ExitCode == 70, mode + ": " + rejected.ExitCode + Environment.NewLine +
                rejected.StandardOutput + rejected.StandardError);
        }
    }
}

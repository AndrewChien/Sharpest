using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class NativeStructImportTests
{
    private static readonly (string Name, string Rust, string Value)[] Types =
    [
        ("byte", "u8", "255"), ("sbyte", "i8", "-123"), ("short", "i16", "-12345"),
        ("ushort", "u16", "65432"), ("char", "u16", "(char)0xd800"),
        ("int", "i32", "-1234567"), ("uint", "u32", "4000000000u"), ("long", "i64", "-5000000000L"),
        ("ulong", "u64", "18000000000000000000UL"), ("nint", "isize", "(nint)(-5000000000L)"),
        ("nuint", "usize", "(nuint)18000000000000000000UL"),
        ("float", "f32", "BitConverter.UInt32BitsToSingle(0x7fc12345u)"), ("double", "f64", "-0.0"),
        ("E0", "u8", "(E0)255"), ("E1", "i8", "(E1)(-123)"), ("E2", "i16", "(E2)(-12345)"),
        ("E3", "u16", "(E3)65432"), ("E4", "i32", "(E4)(-1234567)"), ("E5", "u32", "(E5)4000000000u"),
        ("E6", "i64", "(E6)(-5000000000L)"), ("E7", "u64", "(E7)18000000000000000000UL")
    ];
    private const string Enums = "enum E0:byte{Zero}enum E1:sbyte{Zero}enum E2:short{Zero}enum E3:ushort{Zero}" +
        "enum E4:int{Zero}enum E5:uint{Zero}enum E6:long{Zero}enum E7:ulong{Zero}";
    private const string Imports = "using System;using System.Runtime.InteropServices;";
    private const string Structure = "[StructLayout(LayoutKind.Sequential)]struct S{public long Value;}";
    public static IEnumerable<object[]> FieldTypes() => Types.Select(type => new object[] { type.Name });

    private static Compilation Compile(string declarations, string body = "return 0;") => Compilation.Create(new SourceFile("imports.sp",
        Imports + Structure + "[StructLayout(LayoutKind.Sequential)]struct Other{public long Value;}unsafe static class Program{" +
        declarations + "static int Main(){" + body + "}}"));

    [Theory]
    [MemberData(nameof(FieldTypes))]
    public void Struct_references_and_views_keep_nominal_types_and_native_pointer_calls(string field)
    {
        var compilation = Compilation.Create(new SourceFile("typed.sp", Imports + Enums +
            "[StructLayout(LayoutKind.Sequential)]struct S{public byte First;public " + field + " Value;public byte Last;}" + """
            unsafe static class Program {
                [DllImport("fixture.dll",CharSet=CharSet.Unicode)]static extern void Exchange(scoped in S input,ref S target,out S previous);
                [DllImport("fixture.dll",CharSet=CharSet.Unicode)]static extern int Copy(ReadOnlySpan<S> source,Span<S> destination);
                static int Main() {
                    S input=default;S target=default;Exchange(in input,ref target,out S previous);
                    S[] source={previous};S[] destination={default};return Copy(source,destination);
                }
            }
            """));
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        var ir = compilation.EmitLlvm();
        Assert.Matches(@"call void %\w+\(ptr [^,]+, ptr [^,]+, ptr [^)]+\)", ir);
        Assert.Matches(@"call i32 %\w+\(ptr %\w+, i32 %\w+, ptr %\w+, i32 %\w+\)", ir);
        var import = compilation.Lir!.Functions.SelectMany(function => function.Blocks).SelectMany(block => block.Instructions)
            .OfType<LirCall>().Single(call => call.Function.SourceName == "Exchange").Function;
        var symbol = Assert.IsType<NamedTypeSymbol>(import.Parameters[0].Type);
        Assert.True(symbol.HasSequentialNativeLayout);
        Assert.All(import.Parameters, parameter => Assert.Same(symbol, parameter.Type));
    }

    [Theory]
    [InlineData("void Read(in S value)")]
    [InlineData("void Read(ref S value)")]
    [InlineData("void Read(out S value)")]
    [InlineData("int Read(ReadOnlySpan<S> values)")]
    [InlineData("int Read(Span<S> values)")]
    public void Nested_char_fields_require_explicit_unicode(string declaration)
    {
        var compilation = Compilation.CreateLibrary(new SourceFile("char.sp", Imports + """
            [StructLayout(LayoutKind.Sequential)]struct Inner{public char Unit;}
            [StructLayout(LayoutKind.Sequential)]struct S{public Inner Inner;}
            static class Native{
            """ + "[DllImport(\"fixture.dll\")]static extern " + declaration + ";}"));
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == "SHP3072");
    }

    [Fact]
    public void Ushort_enum_storage_is_not_a_char_and_optional_in_defaults_keep_existing_binding()
    {
        var compilation = Compilation.Create(new SourceFile("default.sp", Imports + """
            enum E:ushort{Zero}
            [StructLayout(LayoutKind.Sequential)]struct S{public E Value;}
            unsafe static class Program {
                [DllImport("fixture.dll")]static extern int Read(in S input=default);
                static int Main()=>Read();
            }
            """));
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        Assert.Matches(@"call i32 %\w+\(ptr [^)]+\)", compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("S value;Read(in value);return 0;", "SHP2001")]
    [InlineData("S value;Edit(ref value);return 0;", "SHP2001")]
    [InlineData("S value=default;Both(in value,ref value);return 0;", "OWN2002")]
    [InlineData("S[] values={default};Copy(values,values);return 0;", "OWN2002")]
    [InlineData("ReadOnlySpan<S> values=new S[]{default};Edit(ref values[0]);return 0;", "SHP3006")]
    [InlineData("Other value=default;Edit(ref value);return 0;", "SHP1004")]
    [InlineData("Other[] values={default};ReadAll(values);return 0;", "SHP1004")]
    public void Calls_keep_initialization_nominal_types_and_borrow_permissions(string body, string code)
    {
        var compilation = Compile("""
            [DllImport("fixture.dll")]static extern int Read(in S value);
            [DllImport("fixture.dll")]static extern void Edit(ref S value);
            [DllImport("fixture.dll")]static extern void Both(in S first,ref S second);
            [DllImport("fixture.dll")]static extern void Copy(ReadOnlySpan<S> source,Span<S> destination);
            [DllImport("fixture.dll")]static extern void ReadAll(ReadOnlySpan<S> source);
            """, body);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
    }

    [Theory]
    [InlineData("void Read(S value)")]
    [InlineData("S Read()")]
    [InlineData("void Read(in S? value)")]
    [InlineData("void Read(S[] values)")]
    [InlineData("void Read(ref Span<S> values)")]
    [InlineData("void Read(Span<S> values=default)")]
    public void Byvalue_return_nullable_owned_and_handle_reference_shapes_remain_rejected(string declaration)
    {
        Assert.Contains(Compile("[DllImport(\"fixture.dll\")]static extern " + declaration + ";").Diagnostics,
            diagnostic => diagnostic.Code == "SHP3072");
    }

    [Fact]
    public void Matching_layouts_do_not_merge_distinct_entry_contracts()
    {
        foreach (var parameter in new[] { "in Other value", "ref S value", "out S value", "ReadOnlySpan<S> values" })
        {
            var compilation = Compile("""
                [DllImport("fixture.dll",EntryPoint="read")]static extern void First(in S value);
                """ + "[DllImport(\"fixture.dll\",EntryPoint=\"read\")]static extern void Second(" + parameter + ");");
            Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == "SHP3072");
        }
    }

    [WindowsTheory]
    [InlineData(true)]
    public async Task Rust_structs_roundtrip_fields_and_aliases_through_interpreter_and_native_library(bool optimize)
    {
        using var directory = new TestDirectory();
        var sourceRoot = Path.Combine(AppContext.BaseDirectory, "TestInputs", "NativeStructImports");
        var model = await File.ReadAllTextAsync(Path.Combine(sourceRoot, "Model.sp"));
        var fixture = await File.ReadAllTextAsync(Path.Combine(sourceRoot, "math.rs"));
        var structures = string.Join("", Types.Select((type, index) =>
            $"[StructLayout(LayoutKind.Sequential)]struct Sample{index}{{public byte Tag;public {type.Name} Value;public byte Tail;}}"));
        var imports = string.Join("", Types.Select((_, index) =>
            $"[DllImport(\"struct_math.dll\",EntryPoint=\"width_{index}\",CharSet=CharSet.Unicode)]static extern void Exchange{index}(in Sample{index} input,ref Sample{index} target,out Sample{index} previous);"));
        var checks = string.Join("", Types.Select((type, index) =>
        {
            var comparison = type.Name == "float" ? "BitConverter.SingleToUInt32Bits(target.Value)!=0x7fc12345u"
                : type.Name == "double" ? "BitConverter.DoubleToUInt64Bits(target.Value)!=0x8000000000000000UL"
                : "target.Value!=" + type.Value;
            return $"{{Sample{index} input=new(){{Tag=0x81,Value={type.Value},Tail=0x5a}};" +
                $"Sample{index} target=new(){{Tag=3,Tail=4}};Exchange{index}(in input,ref target,out var previous);" +
                $"if(target.Tag!=0x81 || {comparison} || target.Tail!=0x5a || previous.Tag!=3 || previous.Value!=default({type.Name}) || previous.Tail!=4)return {index + 21};}}";
        }));
        var entry = Imports + Enums + structures + "unsafe static class Widths{" + imports + "public static int Run(){" + checks + "return 0;}}" + """
            static class Program {
                public static int Run() {int result=Sharpest.Interop.Scenario.Run();return result==0 ? Widths.Run() : result;}
                static int Main(){int result=Run();Console.WriteLine(result);return result;}
            }
            """;
        var rustWidths = string.Join(Environment.NewLine, Types.Select((type, index) =>
            $"#[no_mangle]pub unsafe extern \"C\" fn width_{index}(input:*const Sample<{type.Rust}>,target:*mut Sample<{type.Rust}>,previous:*mut Sample<{type.Rust}>){{previous.write(target.read());target.write(input.read());}}"));
        var rustFile = Path.Combine(directory.Path, "fixture.rs");
        await File.WriteAllTextAsync(rustFile, fixture + """

            #[repr(C)]#[derive(Clone,Copy)]pub struct Sample<T>{tag:u8,value:T,tail:u8}

            """ + rustWidths);
        var rustBuild = await ProcessRunner.RunAsync("rustc",
            ["--edition=2021", "--crate-type=cdylib", "-C", "opt-level=1", "-C", "panic=abort", rustFile, "-o", Path.Combine(directory.Path, "struct_math.dll")],
            TimeSpan.FromSeconds(25));
        Assert.True(rustBuild.ExitCode == 0, rustBuild.StandardOutput + rustBuild.StandardError);
        var compilation = Compilation.Create(new SourceFile(Path.Combine(directory.Path, "Model.sp"), model),
            new SourceFile(Path.Combine(directory.Path, "entry.sp"), entry));
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        var interpreted = compilation.InterpretWithResources();
        Assert.Equal(0, interpreted.ExitCode);
        Assert.Equal("0", interpreted.StandardOutput.Trim());
        Assert.Equal(interpreted.AllocationCount, interpreted.DropCount);
        await NativeBuild.BuildLibraryAsync(compilation, Path.Combine(directory.Path, "consumer.dll"), [new("run", "Program.Run")], optimize)
            .WaitAsync(TimeSpan.FromSeconds(30));
        var consumer = Path.Combine(directory.Path, "consumer.rs");
        await File.WriteAllTextAsync(consumer, """
            #[link(name="consumer")]extern "C"{fn run()->i32;}
            fn main(){unsafe{assert_eq!(run(),0);}println!("ok");}
            """);
        var executable = Path.Combine(directory.Path, "consumer.exe");
        var build = await ProcessRunner.RunAsync("rustc",
            ["--edition=2021", "-C", "opt-level=1", "-C", "panic=abort", "-L", "native=" + directory.Path, consumer, "-o", executable],
            TimeSpan.FromSeconds(25));
        Assert.True(build.ExitCode == 0, build.StandardOutput + build.StandardError);
        var result = await ProcessRunner.RunAsync(executable, [], TimeSpan.FromSeconds(5));
        Assert.True(result.ExitCode == 0, result.StandardOutput + result.StandardError);
        Assert.Equal("ok", result.StandardOutput.Trim());
    }
}

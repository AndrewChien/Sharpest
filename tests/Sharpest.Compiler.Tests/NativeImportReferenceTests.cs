using System.Runtime.InteropServices;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class NativeImportReferenceTests
{
    private static Compilation Compile(string declaration, string body = "return 0;") => Compilation.Create(new SourceFile("references.sp",
        "using System;using System.Runtime.InteropServices;unsafe static class Program{" + declaration + "static int Main(){" + body + "}}"));

    [Theory]
    [InlineData("byte", "i8")] [InlineData("sbyte", "i8")] [InlineData("short", "i16")]
    [InlineData("ushort", "i16")] [InlineData("char", "i16")] [InlineData("int", "i32")] [InlineData("uint", "i32")]
    [InlineData("long", "i64")] [InlineData("ulong", "i64")] [InlineData("nint", "i64")] [InlineData("nuint", "i64")]
    [InlineData("float", "float")] [InlineData("double", "double")]
    public void Scalar_borrows_use_the_native_pointer_abi(string type, string llvm)
    {
        var declarations = $"[DllImport(\"fixture.dll\",CharSet=CharSet.Unicode)]static extern {type} Read(in {type} value);" +
            $"[DllImport(\"fixture.dll\",CharSet=CharSet.Unicode)]static extern void Change(scoped ref {type} output,{type} value);" +
            $"[DllImport(\"fixture.dll\",CharSet=CharSet.Unicode)]static extern void Fill(out {type} output);";
        var compilation = Compile(declarations, $"{type} value=default;_ = Read(in value);Change(ref value,default);Fill(out var output);_ = Read(output);return 0;");
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var ir = compilation.EmitLlvm();
        Assert.Matches("call " + llvm + @" %\w+\(ptr ", ir);
        Assert.Matches(@"call void %\w+\(ptr [^,]+, " + llvm + " ", ir);
        Assert.Matches(@"call void %\w+\(ptr [^)]+\)", ir);
        Assert.DoesNotContain(compilation.Lir!.Functions, function => function.Symbol.SourceName is "Read" or "Change" or "Fill");
    }

    [Theory]
    [InlineData("ref bool value", "SHP3072")] [InlineData("out string value", "SHP3072")]
    [InlineData("in int[] value", "SHP3072")] [InlineData("ref int? value", "SHP3072")]
    [InlineData("ref readonly int value", "SHP3072")]
    [InlineData("ref int value=7", "SHP3050")] [InlineData("out int value=7", "SHP3050")]
    [InlineData("scoped int value", "SHP3069")] [InlineData("scoped scoped ref int value", "SHP0001")]
    [InlineData("[In] ref int value", "SHP3072")]
    public void Unsupported_reference_declarations_keep_precise_diagnostics(string parameter, string code)
    {
        var compilation = Compile("[DllImport(\"fixture.dll\")]static extern void Apply(" + parameter + ");");
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
    }

    [Theory]
    [InlineData("int value;_ = Read(in value);return 0;", "SHP2001")]
    [InlineData("int value;Change(ref value,7);return 0;", "SHP2001")]
    [InlineData("int value=1;Pair(ref value,ref value);return 0;", "OWN2002")]
    [InlineData("int value=1;Both(in value,ref value);return 0;", "OWN2002")]
    [InlineData("ReadOnlySpan<int> values=new int[]{1};Change(ref values[0],7);return 0;", "SHP3006")]
    [InlineData("long value=1;Change(ref value,7);return 0;", "SHP1004")]
    [InlineData("Change(ref 7,7);return 0;", "SHP3004")]
    public void Calls_keep_initialization_exclusivity_and_reference_permissions(string body, string code)
    {
        var compilation = Compile("[DllImport(\"fixture.dll\")]static extern int Read(in int value);" +
            "[DllImport(\"fixture.dll\")]static extern void Change(ref int output,int value);" +
            "[DllImport(\"fixture.dll\")]static extern void Pair(ref int left,ref int right);" +
            "[DllImport(\"fixture.dll\")]static extern void Both(in int left,ref int right);", body);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
    }

    [Fact]
    public void Entry_point_contracts_distinguish_value_in_ref_and_out()
    {
        foreach (var mode in new[] { "in ", "ref ", "out " })
            Assert.Contains(Compile("[DllImport(\"fixture.dll\",EntryPoint=\"apply\")]static extern void First(int value);" +
                "[DllImport(\"fixture.dll\",EntryPoint=\"apply\")]static extern void Second(" + mode + "int value);").Diagnostics,
                diagnostic => diagnostic.Code == "SHP3072");
        Assert.Contains(Compile("[DllImport(\"fixture.dll\",EntryPoint=\"apply\")]static extern void First(in int value);" +
            "[DllImport(\"fixture.dll\",EntryPoint=\"apply\")]static extern void Second(ref int value);").Diagnostics,
            diagnostic => diagnostic.Code == "SHP3072");
        var same = Compile("[DllImport(\"fixture.dll\",EntryPoint=\"read\")]static extern int First(scoped in int value=7);" +
            "[DllImport(\"FIXTURE.DLL\",EntryPoint=\"read\")]static extern int Second(in int value);", "return First()+Second(3);");
        Assert.True(same.Success, string.Join("\n", same.Diagnostics));
        Assert.Equal(1, same.EmitLlvm().Split("@__imp_read = external global ptr").Length - 1);
    }

    [WindowsTheory] [InlineData(true)]
    public async Task Rust_scalar_pointers_match_interpreter_exe_and_library(bool optimize)
    {
        using var directory = new TestDirectory();
        var dll = Path.Combine(directory.Path, "borrow_fixture.dll");
        string[] types = ["byte", "sbyte", "short", "ushort", "char", "int", "uint", "long", "ulong", "nint", "nuint", "float", "double"];
        string[] rustTypes = ["u8", "i8", "i16", "u16", "u16", "i32", "u32", "i64", "u64", "isize", "usize", "f32", "f64"];
        string[] values = ["255", "-123", "-12345", "65432", "'中'", "-1234567", "4000000000u", "-5000000000L", "18000000000000000000UL",
            "(nint)(-12345)", "(nuint)4000000000u", "BitConverter.UInt32BitsToSingle(0x7FC01234u)", "-0.0"];
        var rustFunctions = types.Zip(rustTypes).Select(pair =>
            $"#[no_mangle] pub unsafe extern \"C\" fn read_{pair.First}(value:*const {pair.Second})->{pair.Second}{{*value}}\n" +
            $"#[no_mangle] pub unsafe extern \"C\" fn change_{pair.First}(output:*mut {pair.Second},value:{pair.Second}){{output.write(value);}}\n" +
            $"#[no_mangle] pub unsafe extern \"C\" fn fill_{pair.First}(output:*mut {pair.Second},value:{pair.Second}){{output.write(value);}}");
        var rust = Path.Combine(directory.Path, "fixture.rs");
        await File.WriteAllTextAsync(rust, string.Join("\n", rustFunctions) + "\n" + """
            static mut TRACE:i32=0;
            #[no_mangle] pub extern "C" fn next(value:i32)->i32{unsafe{TRACE=TRACE*10+value;}value}
            #[no_mangle] pub extern "C" fn trace()->i32{unsafe{TRACE}}
            #[no_mangle] pub extern "C" fn same(left:*const i32,right:*const i32)->i32{(left==right) as i32}
            #[no_mangle] pub unsafe extern "C" fn read_default(value:*const i32)->i32{*value}
            """);
        var rustBuild = await ProcessRunner.RunAsync("rustc", ["--edition=2021", "--crate-type=cdylib", "-C", "opt-level=1", "-C", "panic=abort", rust, "-o", dll], TimeSpan.FromSeconds(25));
        Assert.True(rustBuild.ExitCode == 0, rustBuild.StandardOutput + rustBuild.StandardError);
        var declarations = types.Select(type =>
            $"[DllImport(\"borrow_fixture.dll\",EntryPoint=\"read_{type}\",CharSet=CharSet.Unicode)]static extern {type} Read_{type}(in {type} value);" +
            $"[DllImport(\"borrow_fixture.dll\",EntryPoint=\"change_{type}\",CharSet=CharSet.Unicode)]static extern void Change_{type}(ref {type} output,{type} value);" +
            $"[DllImport(\"borrow_fixture.dll\",EntryPoint=\"fill_{type}\",CharSet=CharSet.Unicode)]static extern void Fill_{type}(out {type} output,{type} value);");
        var checks = types.Select((type, index) => {
            var actual = "Read_" + type + "(output)";
            var comparison = type == "float" ? "BitConverter.SingleToUInt32Bits(" + actual + ")!=0x7FC01234u"
                : type == "double" ? "BitConverter.DoubleToUInt64Bits(" + actual + ")!=0x8000000000000000UL" : actual + "!=" + values[index];
            return "{" + type + " value=default;Change_" + type + "(ref value," + values[index] + ");Fill_" + type + "(out var output,Read_" + type + "(in value));if(" + comparison + ")return " + (index + 1) + ";}";
        });
        var source = "using System;using System.Runtime.InteropServices;struct Packet{public byte First;public ushort Second;public long Tail;}unsafe static class Program{" + string.Join("", declarations) + """
            [DllImport("borrow_fixture.dll",EntryPoint="next")]static extern int Next(int value);
            [DllImport("borrow_fixture.dll",EntryPoint="trace")]static extern int Trace();
            [DllImport("borrow_fixture.dll",EntryPoint="same")]static extern int Same(in int left,in int right);
            [DllImport("borrow_fixture.dll",EntryPoint="read_default")]static extern int ReadDefault(scoped in int value=7);
            public static int Run(){
            """ + string.Join("", checks) + """
                Packet packet=default;packet.Tail=9000000000L;
                Change_byte(ref packet.First,250);Fill_ushort(out packet.Second,65000);
                if(packet.First!=250 || packet.Second!=65000 || packet.Tail!=9000000000L)return 14;
                int[] array={3,4};Span<int> view=array;
                Change_int(ref view[0],8);Fill_int(out view[1],9);
                if(view[0]!=8 || view[1]!=9)return 15;
                ReadOnlySpan<int> first=array;ReadOnlySpan<int> second=array;
                if(Same(in first[0],in second[0])!=1 || Same(in first[0],in second[1])!=0)return 16;
                int local=5;ref readonly int alias=ref local;
                if(Same(in local,in alias)!=1 || ReadDefault()!=7 || ReadDefault(9)!=9)return 17;
                Fill_int(value:Next(1),output:out array[Next(0)]);
                if(Trace()!=10 || array[0]!=1 || array[1]!=9)return 18;
                int ranged=7;Change_int(ref ranged,-123);if(ranged>=0)return 19;
                Fill_int(out _,4);Fill_int(out int declared,6);if(declared!=6)return 20;
                return 0;
            }
            static int Main(){int result=Run();Console.WriteLine(result);return result;}
            }
            """;
        var compilation = Compilation.Create(new SourceFile(Path.Combine(directory.Path, "Program.sp"), source));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var interpreted = compilation.InterpretWithResources();
        Assert.Equal(0, interpreted.ExitCode);
        Assert.Equal("0\n", interpreted.StandardOutput.Replace("\r\n", "\n"));
        Assert.Equal(interpreted.AllocationCount, interpreted.DropCount);
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "consumer.exe"), optimize).WaitAsync(TimeSpan.FromSeconds(30));
        var result = await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(5));
        Assert.Equal(0, result.ExitCode);
        Assert.Equal("0\n", result.StandardOutput.Replace("\r\n", "\n"));
        var libraryBuild = await NativeBuild.BuildLibraryAsync(compilation, Path.Combine(directory.Path, "consumer.dll"), [new("run", "Program.Run")], optimize).WaitAsync(TimeSpan.FromSeconds(30));
        var dependency = NativeLibrary.Load(dll);
        try {
            var library = NativeLibrary.Load(libraryBuild.LibraryPath);
            try { Assert.Equal(0, Marshal.GetDelegateForFunctionPointer<RunNative>(NativeLibrary.GetExport(library, "run"))()); }
            finally { NativeLibrary.Free(library); }
        }
        finally { NativeLibrary.Free(dependency); }
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int RunNative();
}

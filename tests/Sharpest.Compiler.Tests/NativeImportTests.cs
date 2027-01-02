using System.Runtime.InteropServices;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class NativeImportTests
{
    private static Compilation Compile(string source,string path="imports.sp") => Compilation.Create(new SourceFile(path,source));
    private static string Program(string declaration,string body="return Read(7);",bool unsafeContext=true) =>
        "using System.Runtime.InteropServices;"+(unsafeContext?"unsafe ":"")+"static class Program{"+declaration+"static int Main(){"+body+"}}";

    [Theory]
    [InlineData("byte")] [InlineData("sbyte")] [InlineData("short")] [InlineData("ushort")] [InlineData("char")]
    [InlineData("int")] [InlineData("uint")] [InlineData("long")] [InlineData("ulong")]
    [InlineData("nint")] [InlineData("nuint")] [InlineData("float")] [InlineData("double")]
    public void Scalar_signatures_emit_import_table_calls(string type)
    {
        var source=Program("[DllImport(\"fixture.dll\",EntryPoint=\"sp_echo\",CharSet=CharSet.Unicode,ExactSpelling=true)]static extern "+type+" Read("+type+" input);",
            "_ = Read(("+type+")7);return 0;");
        var compilation=Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var ir=compilation.EmitLlvm();
        Assert.Contains("@__imp_sp_echo = external global ptr",ir);
        Assert.Contains("load ptr, ptr @__imp_sp_echo",ir);
        Assert.DoesNotContain(compilation.Lir!.Functions,method=>method.Symbol.SourceName=="Read");
    }

    [Theory]
    [InlineData("static extern int Read(int value);")]
    [InlineData("[DllImport(\"x.dll\")]static int Read(int value)=>value;")]
    [InlineData("[DllImport(\"x.dll\")]extern int Read(int value);")]
    [InlineData("[DllImport(\"x.dll\")]static extern bool Read(int value);")]
    [InlineData("[DllImport(\"x.dll\")]static extern int Read(bool value);")]
    [InlineData("[DllImport(\"x.dll\")]static extern string Read(int value);")]
    [InlineData("[DllImport(\"x.dll\")]static extern int Read(int[] value);")]
    [InlineData("[DllImport(\"x.dll\")]static extern int Read(System.ReadOnlySpan<int> value);")]
    [InlineData("[DllImport(\"x.dll\")]static extern int Read(ref int value);")]
    [InlineData("[DllImport(\"x.dll\")]static extern int Read(out int value);")]
    [InlineData("[DllImport(\"x.dll\")]static extern ref int Read(int value);")]
    [InlineData("[DllImport(\"x.dll\")]static extern T Read<T>(T value);")]
    [InlineData("[DllImport(\"x.dll\")]static extern int Read(int first=1,int second);")]
    [InlineData("[DllImport(\"x.dll\")]static extern char Read(char value);")]
    [InlineData("[DllImport(\"../x.dll\")]static extern int Read(int value);")]
    [InlineData("[DllImport(\"x\")]static extern int Read(int value);")]
    [InlineData("[DllImport(\"x.dll\",EntryPoint=\"#17\")]static extern int Read(int value);")]
    [InlineData("[DllImport(\"x.dll\",SetLastError=true)]static extern int Read(int value);")]
    [InlineData("[DllImport(\"x.dll\",CharSet=CharSet.Ansi)]static extern int Read(int value);")]
    [InlineData("[DllImport(\"x.dll\",ExactSpelling=false)]static extern int Read(int value);")]
    [InlineData("[DllImport(\"x.dll\",PreserveSig=false)]static extern int Read(int value);")]
    [InlineData("[DllImport(\"x.dll\",CallingConvention=CallingConvention.FastCall)]static extern int Read(int value);")]
    [InlineData("[DllImport(\"x.dll\",EntryPoint=\"ExitProcess\")]static extern int Read(int value);")]
    [InlineData("[DllImport(\"x.dll\")][DllImport(\"x.dll\")]static extern int Read(int value);")]
    public void Unsupported_declarations_are_diagnosed_without_loading_a_library(string declaration)
    {
        var compilation=Compile(Program(declaration,"return 0;"));
        Assert.False(compilation.Success);
        Assert.NotEmpty(compilation.Diagnostics);
    }

    [Fact]
    public void Varargs_report_a_diagnostic_instead_of_crashing()
    {
        var compilation=Compile(Program("[DllImport(\"x.dll\")]static extern int Read(__arglist);","return 0;"));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,diagnostic=>diagnostic.Code=="SHP3072" && diagnostic.Message.Contains("__arglist"));
    }

    [Fact]
    public void Imported_calls_require_unsafe_and_do_not_form_delegates_or_entry_points()
    {
        const string declaration="[DllImport(\"x.dll\")]static extern int Read(int value);";
        Assert.Contains(Compile(Program(declaration,unsafeContext:false)).Diagnostics,diagnostic=>diagnostic.Code=="SHP3072");
        Assert.False(Compile(Program(declaration,"System.Func<int,int> call=Read;return call(7);")).Success);
        Assert.False(Compile(Program(declaration,"var call=Read;return call(7);")).Success);
        Assert.False(Compile("using System.Runtime.InteropServices;static class Program{[DllImport(\"x.dll\")]static extern int Main();}").Success);
        Assert.False(Compile("using System.Runtime.InteropServices;static class Api<T>{[DllImport(\"x.dll\")]public static extern int Read(int value);}static class Program{static int Main()=>0;}").Success);
    }

    [Fact]
    public void Aliases_overloads_defaults_and_generic_wrappers_keep_declared_targets()
    {
        var source="using Interop=System.Runtime.InteropServices;using Number=int;unsafe static class Program{"+
            "[Interop.DllImport(\"x.dll\",EntryPoint=\"read_int\",CallingConvention=Interop.CallingConvention.Cdecl)]static extern Number Read(Number value=7);"+
            "[Interop.DllImportAttribute(\"x.dll\",EntryPoint=\"read_long\",CallingConvention=Interop.CallingConvention.StdCall)]static extern long Read(long value);"+
            "static int Wrap<T>(T unused)=>Read();static int Main()=>Wrap(true)+(int)Read(3L);}";
        var compilation=Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var ir=compilation.EmitLlvm();
        Assert.Contains("@__imp_read_int",ir);
        Assert.Contains("@__imp_read_long",ir);
        Assert.Contains(Compile("using System.Runtime.InteropServices;class DllImportAttribute{}unsafe static class Program{[DllImport(\"x.dll\")]static extern int Read(int value);static int Main()=>0;}").Diagnostics,diagnostic=>diagnostic.Code=="SHP3072");
    }

    [Fact]
    public void Conflicting_entry_points_are_rejected_and_identical_declarations_share_an_import()
    {
        const string first="[DllImport(\"x.dll\",EntryPoint=\"read\")]static extern int First(int value);";
        Assert.False(Compile(Program(first+"[DllImport(\"other.dll\",EntryPoint=\"read\")]static extern int Other(int value);","return 0;")).Success);
        Assert.False(Compile(Program(first+"[DllImport(\"x.dll\",EntryPoint=\"read\")]static extern long Other(int value);","return 0;")).Success);
        var compilation=Compile(Program(first+"[DllImport(\"X.DLL\",EntryPoint=\"read\")]static extern int Other(int input);","return First(3)+Other(4);"));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Equal(1,compilation.EmitLlvm().Split("@__imp_read = external global ptr").Length-1);
    }

    [WindowsTheory]
    [InlineData("sharpest_missing_import_fixture_0320.dll","missing",false)]
    [InlineData("kernel32.dll","sharpest_missing_import_entry_0320",true)]
    public void Load_failures_report_the_real_error_and_release_interpreter_handles(string library,string entry,bool missingEntry)
    {
        var source=Program($"[DllImport(\"{library}\",EntryPoint=\"{entry}\")]static extern int Read(int value);");
        var compilation=Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var interpreter=new Interpreter(compilation.Hir!);
        for(var attempt=0;attempt<2;attempt++){
            var error=Record.Exception(()=>interpreter.Run());
            Assert.IsType(missingEntry?typeof(EntryPointNotFoundException):typeof(DllNotFoundException),error);
        }
    }

    [WindowsTheory] [InlineData(true)]
    public async Task Rust_scalar_library_matches_interpreter_native_exe_and_native_library(bool optimize)
    {
        using var directory=new TestDirectory();
        var rust=Path.Combine(directory.Path,"fixture.rs");
        var dll=Path.Combine(directory.Path,"interop_fixture.dll");
        string[] types=["byte","sbyte","short","ushort","char","int","uint","long","ulong","nint","nuint","float","double"];
        string[] rustTypes=["u8","i8","i16","u16","u16","i32","u32","i64","u64","isize","usize","f32","f64"];
        var functions=types.Zip(rustTypes).Select(pair=>$"#[no_mangle] pub extern \"C\" fn echo_{pair.First}(value:{pair.Second})->{pair.Second}{{value}}");
        await File.WriteAllTextAsync(rust,string.Join("\n",functions)+"\n"+"""
            static mut TRACE:u32=0;
            #[no_mangle] pub extern "C" fn reset(){unsafe{TRACE=0;}}
            #[no_mangle] pub extern "C" fn next(value:i32)->i32{unsafe{TRACE=TRACE*10+value as u32;}value}
            #[no_mangle] pub extern "C" fn trace()->u32{unsafe{TRACE}}
            #[no_mangle] pub extern "C" fn pair(first:i32,last:i32)->i32{first*10+last}
            #[no_mangle] pub extern "C" fn mixed(a:i32,b:f64,c:i64,d:f32,e:u64,f:u16)->i64{
                a as i64+b as i64+c+d as i64+e as i64+f as i64
            }
            """);
        var rustBuild=await ProcessRunner.RunAsync("rustc",["--edition=2021","--crate-type=cdylib","-C","opt-level=1","-C","panic=abort",rust,"-o",dll],TimeSpan.FromSeconds(25));
        Assert.True(rustBuild.ExitCode==0,rustBuild.StandardOutput+rustBuild.StandardError);
        var declarations=types.Select(type=>$"[DllImport(\"interop_fixture.dll\",EntryPoint=\"echo_{type}\",CharSet=CharSet.Unicode,ExactSpelling=true)]static extern {type} Echo_{type}({type} value);");
        var source="using System;using System.Runtime.InteropServices;unsafe static class Program{"+string.Join("",declarations)+"""
            [DllImport("interop_fixture.dll",EntryPoint="reset")]static extern void Reset();
            [DllImport("interop_fixture.dll",EntryPoint="next")]static extern int Next(int value);
            [DllImport("interop_fixture.dll",EntryPoint="trace")]static extern uint Trace();
            [DllImport("interop_fixture.dll",EntryPoint="pair")]static extern int Pair(int first,int last=4);
            [DllImport("interop_fixture.dll",EntryPoint="mixed")]static extern long Mixed(int a,double b,long c,float d,ulong e,ushort f);
            public static int Run(){
                Reset();
                if(Pair(last:Next(1),first:Next(2))!=21 || Trace()!=12u || Pair(3)!=34)return 1;
                if(Echo_byte(255)!=255 || Echo_sbyte(-123)!=-123 || Echo_short(-12345)!=-12345 || Echo_ushort(65432)!=65432)return 2;
                if(Echo_char('中')!='中' || Echo_int(-1234567)!=-1234567 || Echo_uint(4000000000u)!=4000000000u)return 3;
                if(Echo_long(-5000000000L)!=-5000000000L || Echo_ulong(18000000000000000000UL)!=18000000000000000000UL)return 4;
                if(Echo_nint((nint)(-12345))!=(nint)(-12345) || Echo_nuint((nuint)4000000000u)!=(nuint)4000000000u)return 5;
                if(Echo_float(1.25f)!=1.25f || Echo_double(-2.5)!=-2.5)return 6;
                if(BitConverter.SingleToUInt32Bits(Echo_float(BitConverter.UInt32BitsToSingle(0x7FC01234u)))!=0x7FC01234u)return 7;
                if(BitConverter.DoubleToUInt64Bits(Echo_double(-0.0))!=0x8000000000000000UL)return 8;
                if(Mixed(1,2.0,3L,4.0f,5UL,6)!=21L)return 9;
                return 0;
            }
            static int Main(){int result=Run();Console.WriteLine(result);return result;}
            }
            """;
        var compilation=Compile(source,Path.Combine(directory.Path,"Program.sp"));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var interpreted=compilation.InterpretWithResources();
        Assert.Equal(0,interpreted.ExitCode);
        Assert.Equal("0\n",interpreted.StandardOutput.Replace("\r\n","\n"));
        Assert.Equal(0,interpreted.AllocationCount);
        Assert.Equal(0,interpreted.DropCount);
        // Run P/Invoke in a child process so its DLL handles cannot pin the fixture in the test host.
        var reference=source.Replace("\"interop_fixture.dll\"","@\""+dll.Replace("\"","\"\"")+"\"");
        var referencePath=Path.Combine(directory.Path,"reference.dll");
        var referenceCompilation=CSharpCompilation.Create("NativeImportReference",
            [CSharpSyntaxTree.ParseText(reference,new CSharpParseOptions(LanguageVersion.CSharp12))],
            [MetadataReference.CreateFromFile(typeof(object).Assembly.Location),MetadataReference.CreateFromFile(typeof(Console).Assembly.Location),
                MetadataReference.CreateFromFile(Path.Combine(Path.GetDirectoryName(typeof(object).Assembly.Location)!,"System.Runtime.dll"))],
            new CSharpCompilationOptions(OutputKind.ConsoleApplication,allowUnsafe:true));
        using(var stream=File.Create(referencePath)){
            var emitted=referenceCompilation.Emit(stream);
            Assert.True(emitted.Success,string.Join("\n",emitted.Diagnostics));
        }
        await File.WriteAllTextAsync(Path.ChangeExtension(referencePath,".runtimeconfig.json"),System.Text.Json.JsonSerializer.Serialize(new{
            runtimeOptions=new{tfm="net10.0",framework=new{name="Microsoft.NETCore.App",version=Environment.Version.ToString()}}
        }));
        var referenceResult=await ProcessRunner.RunAsync("dotnet",[referencePath],TimeSpan.FromSeconds(10));
        Assert.Equal(0,referenceResult.ExitCode);
        Assert.Equal("0\n",referenceResult.StandardOutput.Replace("\r\n","\n"));
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,"consumer.exe"),optimize).WaitAsync(TimeSpan.FromSeconds(30));
        var result=await ProcessRunner.RunAsync(build.ExecutablePath,[],TimeSpan.FromSeconds(5));
        Assert.Equal(0,result.ExitCode);
        Assert.Equal("0\n",result.StandardOutput.Replace("\r\n","\n"));
        var libraryBuild=await NativeBuild.BuildLibraryAsync(compilation,Path.Combine(directory.Path,"consumer.dll"),[new("run","Program.Run")],optimize).WaitAsync(TimeSpan.FromSeconds(30));
        var dependency=NativeLibrary.Load(dll);
        try{
            var library=NativeLibrary.Load(libraryBuild.LibraryPath);
            try{Assert.Equal(0,Marshal.GetDelegateForFunctionPointer<RunNative>(NativeLibrary.GetExport(library,"run"))());}
            finally{NativeLibrary.Free(library);}
        }finally{NativeLibrary.Free(dependency);}
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int RunNative();
}

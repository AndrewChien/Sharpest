using System.Runtime.InteropServices;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class NativeImportBufferTests
{
    private static Compilation Compile(string declarations, string body="return 0;") => Compilation.Create(new SourceFile("buffers.sp",
        "using System;using System.Runtime.InteropServices;struct Pair{public int Value;}unsafe static class Program{"+declarations+"static int Main(){"+body+"}}"));

    [Theory]
    [InlineData("byte")] [InlineData("sbyte")] [InlineData("short")] [InlineData("ushort")] [InlineData("char")]
    [InlineData("int")] [InlineData("uint")] [InlineData("long")] [InlineData("ulong")]
    [InlineData("nint")] [InlineData("nuint")] [InlineData("float")] [InlineData("double")]
    public void Numeric_views_expand_into_pointer_and_element_count(string type)
    {
        var compilation=Compile("[DllImport(\"fixture.dll\",CharSet=CharSet.Unicode)]static extern int Copy(scoped ReadOnlySpan<"+type+"> source,Span<"+type+"> destination,out int written);",
            type+"[] source={default};"+type+"[] destination={default};return Copy(source,destination,out _);");
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var ir=compilation.EmitLlvm();
        Assert.Contains("@__imp_Copy = external global ptr",ir);
        Assert.Matches(@"call i32 %\w+\(ptr %\w+, i32 %\w+, ptr %\w+, i32 %\w+, ptr [^)]+\)",ir);
        Assert.DoesNotContain(compilation.Lir!.Functions,function=>function.Symbol.SourceName=="Copy");
    }

    [Theory]
    [InlineData("int Read(Span<bool> value)")] [InlineData("int Read(ReadOnlySpan<Pair> value)")]
    [InlineData("int Read(Span<int?> value)")] [InlineData("int Read(in Span<int> value)")]
    [InlineData("int Read(ref ReadOnlySpan<int> value)")] [InlineData("int Read(out Span<double> value)")]
    [InlineData("int Read(ReadOnlySpan<char> value)")]
    [InlineData("int Read(Span<int> value=default)")] [InlineData("Span<int> Read(int value)")]
    [InlineData("int Read([In] ReadOnlySpan<int> value)")]
    public void Unsupported_buffer_contracts_are_rejected(string declaration)
    {
        var compilation=Compile("[DllImport(\"fixture.dll\")]static extern "+declaration+";");
        Assert.Contains(compilation.Diagnostics,diagnostic=>diagnostic.Code=="SHP3072");
    }

    [Theory]
    [InlineData("int[] values={1};Copy(values,values);return 0;","OWN2002")]
    [InlineData("int[] values={1};Span<int> view=values;Copy(view,view);return 0;","OWN2002")]
    [InlineData("ReadOnlySpan<int> view=new int[]{1};Edit(view);return 0;","SHP1004")]
    [InlineData("int[] values={1};ReadOnlySpan<int> view=values;Edit(values);return view[0];","OWN2002")]
    [InlineData("Span<int> view=new int[]{1};Edit(ref view);return 0;","SHP1004")]
    public void Calls_keep_view_access_and_exclusivity_checks(string body,string code)
    {
        var compilation=Compile("[DllImport(\"fixture.dll\")]static extern void Copy(ReadOnlySpan<int> source,Span<int> destination);"+
            "[DllImport(\"fixture.dll\")]static extern void Edit(Span<int> value);",body);
        Assert.Contains(compilation.Diagnostics,diagnostic=>diagnostic.Code==code);
    }

    [Fact]
    public void Repeated_entries_keep_view_element_and_access_contracts()
    {
        const string first="[DllImport(\"fixture.dll\",EntryPoint=\"read\")]static extern int First(ReadOnlySpan<int> value);";
        foreach(var type in new[]{"Span<int>","ReadOnlySpan<uint>","int"})
            Assert.Contains(Compile(first+"[DllImport(\"fixture.dll\",EntryPoint=\"read\")]static extern int Second("+type+" value);").Diagnostics,
                diagnostic=>diagnostic.Code=="SHP3072");
        var same=Compile(first+"[DllImport(\"FIXTURE.DLL\",EntryPoint=\"read\")]static extern int Second(scoped ReadOnlySpan<int> source);",
            "int[] values={1};return First(values)+Second(values);");
        Assert.True(same.Success,string.Join("\n",same.Diagnostics));
        Assert.Equal(1,same.EmitLlvm().Split("@__imp_read = external global ptr").Length-1);
    }

    [WindowsTheory] [InlineData(true)]
    public async Task Rust_bulk_buffers_match_interpreter_native_exe_and_library(bool optimize)
    {
        using var directory=new TestDirectory();
        var dll=Path.Combine(directory.Path,"bulk_fixture.dll");
        string[] types=["byte","sbyte","short","ushort","char","int","uint","long","ulong","nint","nuint","float","double"];
        string[] rustTypes=["u8","i8","i16","u16","u16","i32","u32","i64","u64","isize","usize","f32","f64"];
        string[] values=["255","-123","-12345","65432","'中'","-1234567","4000000000u","-5000000000L","18000000000000000000UL",
            "(nint)(-12345)","(nuint)4000000000u","BitConverter.UInt32BitsToSingle(0x7FC01234u)","-0.0"];
        var copies=types.Zip(rustTypes).Select(pair=>$"#[no_mangle] pub unsafe extern \"C\" fn copy_{pair.First}(source:*const {pair.Second},length:i32,destination:*mut {pair.Second},capacity:i32,written:*mut i32)->i32{{"+
            "written.write(0);if length<0 || capacity<length{return 1;}for i in 0..length as usize{destination.add(i).write(source.add(i).read());}written.write(length);0}");
        var rust=Path.Combine(directory.Path,"fixture.rs");
        await File.WriteAllTextAsync(rust,string.Join("\n",copies)+"\n"+"""
            #[no_mangle] pub unsafe extern "C" fn dot(bias:i32,a:*const f32,alen:i32,b:*const f64,blen:i32,scale:f64,total:*mut f64)->i32{
                if alen!=blen{return -1;}let mut sum=bias as f64;
                for i in 0..alen as usize{sum+=a.add(i).read() as f64*b.add(i).read();}total.write(sum*scale);alen
            }
            #[no_mangle] pub unsafe extern "C" fn overlap(a:*const i32,alen:i32,b:*const i32,blen:i32,item:*const i32)->i32{
                (alen==2 && blen==1 && a.add(1)==b && b==item && *item==4) as i32
            }
            #[no_mangle] pub extern "C" fn empty(a:*const i32,alen:i32,b:*mut f64,blen:i32)->i32{
                (a.is_null() && alen==0 && b.is_null() && blen==0) as i32
            }
            #[no_mangle] pub extern "C" fn lengths(a:*const i32,alen:i32,b:*mut f64,blen:i32)->i32{
                let _=(a,b);alen*10+blen
            }
            #[no_mangle] pub unsafe extern "C" fn set(values:*mut i32,length:i32,item:i32){for i in 0..length as usize{values.add(i).write(item);}}
            """);
        var rustBuild=await ProcessRunner.RunAsync("rustc",["--edition=2021","--crate-type=cdylib","-C","opt-level=1","-C","panic=abort",rust,"-o",dll],TimeSpan.FromSeconds(25));
        Assert.True(rustBuild.ExitCode==0,rustBuild.StandardOutput+rustBuild.StandardError);
        var declarations=types.Select(type=>$"[DllImport(\"bulk_fixture.dll\",EntryPoint=\"copy_{type}\",CharSet=CharSet.Unicode)]static extern int Copy_{type}(ReadOnlySpan<{type}> source,Span<{type}> destination,out int written);");
        var checks=types.Select((type,index)=>{
            var actual="destination[1]";
            var comparison=type=="float"?"BitConverter.SingleToUInt32Bits("+actual+")!=0x7FC01234u"
                :type=="double"?"BitConverter.DoubleToUInt64Bits("+actual+")!=0x8000000000000000UL":actual+"!="+values[index];
            return "{"+type+"[] source={default,"+values[index]+",default};"+type+"[] destination={default,default,default};"+
                "if(Copy_"+type+"(source.AsSpan(1,1),destination.AsSpan(1,1),out var written)!=0 || written!=1 || "+comparison+
                " || destination[0]!=default("+type+") || destination[2]!=default("+type+"))return "+(index+1)+";}";
        });
        var source="using System;using System.Runtime.InteropServices;unsafe static class Program{"+string.Join("",declarations)+"""
            [DllImport("bulk_fixture.dll",EntryPoint="dot")]static extern int Dot(int bias,ReadOnlySpan<float> a,ReadOnlySpan<double> b,double scale,out double total);
            [DllImport("bulk_fixture.dll",EntryPoint="overlap")]static extern int Overlap(ReadOnlySpan<int> a,ReadOnlySpan<int> b,in int item);
            [DllImport("bulk_fixture.dll",EntryPoint="empty")]static extern int Empty(ReadOnlySpan<int> a,Span<double> b);
            [DllImport("bulk_fixture.dll",EntryPoint="lengths")]static extern int Lengths(ReadOnlySpan<int> a,Span<double> b);
            [DllImport("bulk_fixture.dll",EntryPoint="set")]static extern void Set(Span<int> values,int item);
            static int Mark(ref int trace,int value){trace=trace*10+value;return value;}
            public static int Run(){
            """+string.Join("",checks)+"""
                float[] a={1.5f,2.0f};double[] b={2.0,3.0};
                if(Dot(1,a,b,2.0,out double total)!=2 || total!=20.0)return 14;
                int[] shared={2,3,4};ReadOnlySpan<int> all=shared;ReadOnlySpan<int> first=all[1..3];ReadOnlySpan<int> second=all[2..3];
                if(Overlap(first,second,in second[0])!=1)return 15;
                if(Empty(ReadOnlySpan<int>.Empty,Span<double>.Empty)!=1)return 16;
                if(Lengths(all[3..],b.AsSpan(2,0))!=0)return 17;
                Span<int> stack=stackalloc int[]{1,2,3};Set(stack,7);if(stack[0]!=7 || stack[2]!=7)return 18;
                int[] left={0,6,0};int[] right={0,0,0};int trace=0;
                if(Copy_int(destination:right.AsSpan(Mark(ref trace,2),1),source:left.AsSpan(Mark(ref trace,1),1),written:out int count)!=0 || trace!=21 || count!=1 || right[2]!=6)return 19;
                int value=8;ReadOnlySpan<int> literal=[1,2];if(Lengths(literal,b)!=22)return 20;
                Set(right,9);if(right[0]!=9 || right[2]!=9 || value!=8)return 21;
                return 0;
            }
            static int Main(){int result=Run();Console.WriteLine(result);return result;}
            }
            """;
        var compilation=Compilation.Create(new SourceFile(Path.Combine(directory.Path,"Program.sp"),source));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var interpreted=compilation.InterpretWithResources();
        Assert.Equal(0,interpreted.ExitCode);
        Assert.Equal("0\n",interpreted.StandardOutput.Replace("\r\n","\n"));
        Assert.Equal(interpreted.AllocationCount,interpreted.DropCount);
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

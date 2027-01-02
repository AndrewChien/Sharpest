using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class NativePointerBufferTests
{
    private const string Imports = "using System;using System.Runtime.InteropServices;";
    private static Compilation Compile(string declaration, string body = "return 0;", string imports = Imports) =>
        Compilation.Create(new SourceFile("pointers.sp", imports + "unsafe static class Program{" + declaration + "static int Main(){" + body + "}}"));

    [Theory]
    [InlineData("MarshalAs", "UnmanagedType", Imports)]
    [InlineData("Interop.MarshalAsAttribute", "Interop.UnmanagedType", "using System;using Interop=System.Runtime.InteropServices;")]
    [InlineData("global::System.Runtime.InteropServices.MarshalAsAttribute", "global::System.Runtime.InteropServices.UnmanagedType", "using System;")]
    public void Pointer_only_attribute_keeps_language_spans_and_changes_only_the_native_argument_list(string attribute, string unmanaged, string imports)
    {
        var compilation = Compile("[System.Runtime.InteropServices.DllImport(\"fixture.dll\")]static extern int Read([" + attribute + "(" + unmanaged +
            ".LPArray)]ReadOnlySpan<int> source,int bias);", "ReadOnlySpan<int> data=[1,2];return Read(data,7);", imports);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var call = Assert.Single(compilation.Lir!.Functions.SelectMany(function => function.Blocks)
            .SelectMany(block => block.Instructions).OfType<LirCall>(), call => call.Function.NativeImport is not null);
        Assert.True(call.Function.Parameters[0].NativePointerOnly);
        Assert.IsType<SpanTypeSymbol>(call.Function.Parameters[0].Type);
        Assert.Matches(@"call i32 %\w+\(ptr %\w+, i32 (?:7|%\w+)\)", compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("[MarshalAs(UnmanagedType.LPArray)]int value")]
    [InlineData("[MarshalAs(UnmanagedType.LPArray)]ref int value")]
    [InlineData("[MarshalAs(UnmanagedType.LPArray)]ref Span<int> value")]
    [InlineData("[MarshalAs(UnmanagedType.LPArray,SizeParamIndex=1)]Span<int> value")]
    [InlineData("[MarshalAs(UnmanagedType.LPWStr)]ReadOnlySpan<char> value")]
    [InlineData("[MarshalAs(42)]Span<int> value")]
    [InlineData("[MarshalAs(UnmanagedType.LPArray),MarshalAs(UnmanagedType.LPArray)]Span<int> value")]
    [InlineData("[In]Span<int> value")]
    public void Other_parameter_shapes_and_marshalling_options_are_rejected(string parameter)
    {
        var compilation = Compile("[DllImport(\"fixture.dll\",CharSet=CharSet.Unicode)]static extern void Read(" + parameter + ");");
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == "SHP3072");
    }

    [Fact]
    public void Pointer_only_and_pointer_length_signatures_cannot_share_the_same_entry()
    {
        var compilation = Compile("[DllImport(\"fixture.dll\",EntryPoint=\"read\")]static extern void Read(ReadOnlySpan<int> source);" +
            "[DllImport(\"fixture.dll\",EntryPoint=\"read\")]static extern void Other([MarshalAs(UnmanagedType.LPArray)]ReadOnlySpan<int> source);");
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == "SHP3072");
    }

    [Fact]
    public void Same_named_source_attributes_do_not_gain_the_native_contract()
    {
        var compilation = Compile("[DllImport(\"fixture.dll\")]static extern void Read([MarshalAs(UnmanagedType.LPArray)]Span<int> source);",
            imports: Imports + "class MarshalAsAttribute{}");
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == "SHP3072");
    }

    [Theory]
    [InlineData("int[] data={1};Edit(data);return data[0];", true, true)]
    [InlineData("int[] data={1};ReadOnlySpan<int> view=data;Edit(view);return 0;", true, false)]
    [InlineData("int[] data={1};ReadOnlySpan<int> view=data;Edit(data);return view[0];", true, false)]
    [InlineData("int[] data={1};Edit(data);return 0;", false, false)]
    public void Pointer_only_views_keep_permissions_and_unsafe_requirements(string body, bool unsafeContext, bool valid)
    {
        var source = Imports + "static class Program{" +
            "[DllImport(\"fixture.dll\")]static extern void Edit([MarshalAs(UnmanagedType.LPArray)]Span<int> target);" +
            "static " + (unsafeContext ? "unsafe " : "") + "int Main(){" + body + "}}";
        var compilation = Compilation.Create(new SourceFile("permissions.sp", source));
        Assert.Equal(valid, compilation.Success);
    }

    [WindowsTheory] [InlineData(true)]
    public async Task Rust_pointer_buffers_match_interpreter_and_one_native_program_including_struct_abi(bool optimize)
    {
        using var directory = new TestDirectory();
        var rust = Path.Combine(directory.Path, "pointer.rs");
        await File.WriteAllTextAsync(rust, """
            #[repr(C)]pub struct Packet{a:i32,b:i32,c:i32}
            #[no_mangle]pub unsafe extern "C" fn plain(source:*const i32,bias:i32,count:i32,target:*mut i32)->i32{
                let mut sum=bias;for i in 0..count as usize{sum+=*source.add(i);}
                if count>0{*target=sum;}sum
            }
            #[no_mangle]pub unsafe extern "C" fn mixed(source:*const i32,count:i32,target:*mut i32,bias:i32)->i32{
                plain(source,bias,count,target)
            }
            #[no_mangle]pub unsafe extern "C" fn packet(mut value:Packet,target:*mut i32,count:i32)->Packet{
                for i in 0..count as usize{*target.add(i)+=value.a;}value.b+=count;value
            }
            #[no_mangle]pub unsafe extern "C" fn structs(target:*mut Packet,count:i32)->i32{
                let mut sum=0;for i in 0..count as usize{(*target.add(i)).c+=7;sum+=(*target.add(i)).c;}sum
            }
            """);
        var rustBuild = await ProcessRunner.RunAsync("rustc", ["--edition=2021", "--crate-type=cdylib", "-C", "opt-level=1", "-C", "panic=abort", rust,
            "-o", Path.Combine(directory.Path, "pointer.dll")], TimeSpan.FromSeconds(20));
        Assert.True(rustBuild.ExitCode == 0, rustBuild.StandardOutput + rustBuild.StandardError);
        var source = Imports + """
            [StructLayout(LayoutKind.Sequential)]struct Packet{public int A;public int B;public int C;}
            unsafe static class Program{
                [DllImport("pointer.dll",EntryPoint="plain")]static extern int Plain([MarshalAs(UnmanagedType.LPArray)]ReadOnlySpan<int> source,
                    int bias,int count,[MarshalAs(UnmanagedType.LPArray)]Span<int> target);
                [DllImport("pointer.dll",EntryPoint="mixed")]static extern int Mixed(ReadOnlySpan<int> source,
                    [MarshalAs(UnmanagedType.LPArray)]Span<int> target,int bias);
                [DllImport("pointer.dll",EntryPoint="packet")]static extern Packet Transform(Packet value,
                    [MarshalAs(UnmanagedType.LPArray)]Span<int> target,int count);
                [DllImport("pointer.dll",EntryPoint="structs")]static extern int Structs([MarshalAs(UnmanagedType.LPArray)]Span<Packet> target,int count);
                static int Main(){
                    ReadOnlySpan<int> input=[99,2,3,88];Span<int> target=stackalloc int[]{91,0,0,92};
                    if(Plain(input.Slice(1,2),7,2,target.Slice(1,1))!=12 || target[1]!=12 || target[0]!=91 || target[3]!=92)return 1;
                    if(Mixed(input.Slice(1,2),target.Slice(2,1),9)!=14 || target[2]!=14)return 2;
                    if(Plain(ReadOnlySpan<int>.Empty,17,0,Span<int>.Empty)!=17)return 3;
                    Packet value=new(){A=4,B=5,C=6};Packet result=Transform(value,target.Slice(1,2),2);
                    if(result.A!=4 || result.B!=7 || result.C!=6 || value.B!=5 || target[1]!=16 || target[2]!=18)return 4;
                    Packet[] packets={new(){A=1,B=2,C=3},new(){A=4,B=5,C=6},new(){A=7,B=8,C=9}};
                    if(Structs(packets.AsSpan(1),2)!=29 || packets[0].C!=3 || packets[1].C!=13 || packets[2].C!=16)return 5;
                    return 0;
                }
            }
            """;
        var compilation = Compilation.Create(new SourceFile(Path.Combine(directory.Path, "pointer.sp"), source));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(0, result.ExitCode);
        Assert.Equal(result.AllocationCount, result.DropCount);
        var native = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "pointer.exe"), optimize)
            .WaitAsync(TimeSpan.FromSeconds(25));
        var run = await ProcessRunner.RunAsync(native.ExecutablePath, [], TimeSpan.FromSeconds(5));
        Assert.True(run.ExitCode == 0, run.StandardOutput + run.StandardError);
    }
}

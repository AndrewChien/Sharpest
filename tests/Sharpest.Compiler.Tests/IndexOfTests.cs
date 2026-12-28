using System.Runtime.InteropServices;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class IndexOfTests
{
    [Theory] [MemberData(nameof(IndexOfCases.All),MemberType=typeof(IndexOfCases))]
    public void Values_lifetimes_and_evaluation_match_csharp(string name,string source,int expected,int allocations)
    {
        _=name;Assert.Equal(expected,CSharpDifferentialTests.ExecuteCSharp(source));
        var c=FrontendTests.Compile(source);Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        var result=c.InterpretWithResources();Assert.Equal(expected,result.ExitCode);
        Assert.Equal(allocations,result.AllocationCount);Assert.Equal(allocations,result.DropCount);
    }
    [WindowsTheory] [MemberData(nameof(IndexOfCases.Native),MemberType=typeof(IndexOfCases))]
    public async Task Native_values_match(string name,string source,int expected,int allocations,bool optimize)
    {
        _=allocations;var c=FrontendTests.Compile(source);Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        using var directory=new TestDirectory();var build=await NativeBuild.BuildAsync(c,Path.Combine(directory.Path,name+".exe"),optimize);
        Assert.Equal(expected,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }
    [Theory]
    [InlineData("Pair[] a=new Pair[0];return a.AsSpan().IndexOf(new Pair());","SHP3045")]
    [InlineData("Leaf[] a=new Leaf[0];return a.AsSpan().IndexOf(new Leaf());","SHP3045")]
    [InlineData("bool?[] a=new bool?[0];return a.AsSpan().IndexOf(true);","SHP3045")]
    [InlineData("int[] a={3};return a.AsSpan().IndexOf(true);","SHP1004")]
    [InlineData("int[] a={3};return a.AsSpan().IndexOf();","SHP3045")]
    [InlineData("int[] a={3};return a.AsSpan().IndexOf(3,5);","SHP3045")]
    [InlineData("int[] a={3};int needle=3;return a.AsSpan().IndexOf(ref needle);","SHP3045")]
    [InlineData("int[] a={3};int needle=3;return a.AsSpan().IndexOf(in needle);","SHP3045")]
    [InlineData("int[] a={3};int needle;return a.AsSpan().IndexOf(out needle);","SHP3045")]
    [InlineData("int[] a={3};return a.AsSpan().IndexOf(value0:3);","SHP3045")]
    [InlineData("int[] a={3};return a.AsSpan().IndexOf(value:3,value:5);","SHP3045")]
    [InlineData("int[] a={3};return a.AsSpan().IndexOf<int>(3);","SHP3045")]
    [InlineData("int[] a={3};ReadOnlySpan<int> s=a;return s.IndexOf(Replace(ref a));","OWN2002")]
    [InlineData("int[] a={3};return a.AsSpan().IndexOf(Mutate(a));","OWN2002")]
    [InlineData("int[] a={3};return a.AsSpan().IndexOf(Consume(a));","OWN2002")]
    [InlineData("int[] a={3};int[] b={5};return Pick(a,b,true).IndexOf(Replace(ref a));","OWN2002")]
    [InlineData("int[] a={3};int[] b={5};ReadOnlySpan<int> x=a;ReadOnlySpan<int> y=b;return (Choose()?y:x).IndexOf(Replace(ref b));","OWN2002")]
    public void Unsupported_calls_and_source_invalidation_are_rejected(string body,string code)
    {
        var c=FrontendTests.Compile(IndexOfCases.Source(body));Assert.False(c.Success);
        Assert.Contains(c.Diagnostics,d=>d.Code==code);Assert.Throws<InvalidOperationException>(()=>c.EmitLlvm());
    }
    [Fact]
    public void Lowering_reuses_the_evaluated_needle()
    {
        var c=FrontendTests.Compile(IndexOfCases.Source("int[] a={2};int calls=0;return Once(a,ref calls).IndexOf(Needle(ref calls,2));"));
        Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        var instructions=c.Lir!.Functions.Single(f=>f.Symbol.Name=="Main").Blocks.SelectMany(b=>b.Instructions).ToArray();
        var search=Assert.Single(instructions.OfType<LirIndexOfAny>());Assert.Equal(search.First,search.Second);
        Assert.Single(instructions.OfType<LirCall>(),i=>i.Function.Name=="Once");
        Assert.Single(instructions.OfType<LirCall>(),i=>i.Function.Name=="Needle");
    }
    [Theory] [InlineData(0)] [InlineData(1)]
    public void Source_and_needle_require_initialization(int missing)
    {
        var location=new SourceLocation("search.sp",1,1);var type=new SpanTypeSymbol(TypeSymbol.Int,true);
        var source=new Slot(0,"source",type,location);var needle=new Slot(1,"needle",TypeSymbol.Int,location);
        var result=new Slot(2,"result",TypeSymbol.Int,location);var main=new FunctionSymbol(0,"Main","Program",TypeSymbol.Int,[],location);
        var block=new LirBlock(0){Terminator=new LirReturn(Operand.Int(0),location)};
        foreach(var slot in new[]{source,needle}.Where(s=>s.Id!=missing))block.Instructions.Add(new LirDefault(slot,location));
        block.Instructions.Add(new LirIndexOfAny(result,new(source,[]),Operand.From(needle),Operand.From(needle),location));
        var diagnostics=new DiagnosticBag();DefiniteAssignment.Check(new([new(main,[source,needle,result],[block])],main,[]),diagnostics);
        Assert.Contains(diagnostics.Items,d=>d.Code=="SHP2001");
    }
    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Guarded_pages_full_code_units_and_first_match_are_read_only(bool optimize)
    {
        var c=Compilation.CreateLibrary(new SourceFile("search.sp","""
            using System;
            static class Api {
                public static int Char(ReadOnlySpan<char> source,int value)=>source.IndexOf((char)value);
                public static int Byte(ReadOnlySpan<byte> source,int value)=>source.IndexOf((byte)value);
            }
            """));
        Assert.True(c.Success,string.Join("\n",c.Diagnostics));using var directory=new TestDirectory();
        var build=await NativeBuild.BuildLibraryAsync(c,Path.Combine(directory.Path,"search.dll"),[new("chars","Api.Char"),new("bytes","Api.Byte")],optimize);
        Assert.False(NativeCpuStartup.NeedsInitialization(build.ObjectPath));nint module=NativeLibrary.Load(build.LibraryPath);
        try
        {
            foreach(var (name,width,alphabet) in new[]{("chars",2,65536),("bytes",1,256)})
            {
                var search=Marshal.GetDelegateForFunctionPointer<Search>(NativeLibrary.GetExport(module,name));
                Assert.Equal(-1,search(0,0,0));
                int page=Environment.SystemPageSize;nint storage=VirtualAlloc(0,(nuint)(page*3),0x3000,0x04);Assert.NotEqual(0,storage);
                try
                {
                    Assert.True(VirtualProtect(storage,(nuint)page,0x01,out _));Assert.True(VirtualProtect(storage+page*2,(nuint)page,0x01,out _));
                    void Write(nint address,int value)
                    {
                        if(width==2)Marshal.WriteInt16(address,unchecked((short)value));else Marshal.WriteByte(address,(byte)value);
                    }
                    foreach(int length in new[]{0,1,2,3,4,5,7,8,9,15,16,17,31,32,33,63,64,65,127,128,129,257,page/width})
                    foreach(bool atEnd in new[]{false,true})
                    {
                        nint data=storage+page+(atEnd?page-length*width:0);int needle=alphabet-1;
                        Assert.True(VirtualProtect(storage+page,(nuint)page,0x04,out _));
                        for(int i=0;i<length*width;i++)Marshal.WriteByte(data,i,0x81);
                        var original=new byte[length*width];Marshal.Copy(data,original,0,original.Length);
                        Assert.True(VirtualProtect(storage+page,(nuint)page,0x02,out _));Assert.Equal(-1,search(data,length,needle));
                        for(int i=0;i<length;i++)
                        {
                            Assert.True(VirtualProtect(storage+page,(nuint)page,0x04,out _));Write(data+i*width,needle);Write(data+(length-1)*width,needle);
                            Assert.True(VirtualProtect(storage+page,(nuint)page,0x02,out _));Assert.Equal(i,search(data,length,needle));
                            Assert.True(VirtualProtect(storage+page,(nuint)page,0x04,out _));
                            for(int j=0;j<width;j++){Marshal.WriteByte(data,i*width+j,0x81);Marshal.WriteByte(data,(length-1)*width+j,0x81);}
                        }
                        Assert.True(VirtualProtect(storage+page,(nuint)page,0x02,out _));
                        var actual=new byte[original.Length];Marshal.Copy(data,actual,0,actual.Length);Assert.Equal(original,actual);
                    }
                    // Complete byte/UTF-16 alphabets, at a non-vector-aligned address, vector and scalar tail.
                    nint sample=storage+page+width;int lanes=16/width;
                    Assert.True(VirtualProtect(storage+page,(nuint)page,0x04,out _));
                    for(int code=0;code<alphabet;code++)
                    {
                        for(int i=0;i<lanes+1;i++)Write(sample+i*width,(code+1)%alphabet);
                        Write(sample+(lanes-1)*width,code);Write(sample+lanes*width,code);
                        Assert.Equal(lanes-1,search(sample,lanes+1,code));Assert.Equal(0,search(sample+lanes*width,1,code));
                        Assert.Equal(-1,search(sample,lanes-1,code));
                    }
                    if(width==2)foreach(int prefix in new[]{0,8})for(int mask=0;mask<256;mask++)
                    {
                        int expected=prefix+8;
                        for(int i=0;i<prefix+9;i++)Write(sample+i*width,0x8181);
                        for(int lane=0;lane<8;lane++)if((mask&(1<<lane))!=0){Write(sample+(prefix+lane)*width,0x0081);expected=Math.Min(expected,prefix+lane);}
                        Write(sample+(prefix+8)*width,0x0081);Assert.Equal(expected,search(sample,prefix+9,0x0081));
                    }
                    Assert.Equal(-1,search(storage,0,0));Assert.Equal(-1,search(storage+page*2,0,0));
                }
                finally{Assert.True(VirtualFree(storage,0,0x8000));}
            }
        }
        finally{NativeLibrary.Free(module);}
    }
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Search(nint source,int length,int value);
    [DllImport("kernel32",SetLastError=true)] private static extern nint VirtualAlloc(nint address,nuint size,uint type,uint protection);
    [DllImport("kernel32",SetLastError=true)] private static extern bool VirtualProtect(nint address,nuint size,uint protection,out uint old);
    [DllImport("kernel32",SetLastError=true)] private static extern bool VirtualFree(nint address,nuint size,uint type);
}

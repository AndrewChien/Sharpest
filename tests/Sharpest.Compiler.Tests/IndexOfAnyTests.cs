using System.Runtime.InteropServices;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class IndexOfAnyTests
{
    [Theory] [MemberData(nameof(IndexOfAnyCases.All),MemberType=typeof(IndexOfAnyCases))]
    public void Values_lifetimes_and_evaluation_match_csharp(string name,string source,int expected,int allocations)
    {
        _=name;Assert.Equal(expected,CSharpDifferentialTests.ExecuteCSharp(source));
        var c=FrontendTests.Compile(source);Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        var result=c.InterpretWithResources();Assert.Equal(expected,result.ExitCode);
        Assert.Equal(allocations,result.AllocationCount);Assert.Equal(allocations,result.DropCount);
    }
    [WindowsTheory] [MemberData(nameof(IndexOfAnyCases.Native),MemberType=typeof(IndexOfAnyCases))]
    public async Task Native_values_match(string name,string source,int expected,int allocations,bool optimize)
    {
        _=allocations;var c=FrontendTests.Compile(source);Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        using var directory=new TestDirectory();var build=await NativeBuild.BuildAsync(c,Path.Combine(directory.Path,name+".exe"),optimize);
        Assert.Equal(expected,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }
    [Theory]
    [InlineData("Pair[] a=new Pair[0];return a.AsSpan().IndexOfAny(new Pair(),new Pair());","SHP3045")]
    [InlineData("Leaf[] a=new Leaf[0];return a.AsSpan().IndexOfAny(new Leaf(),new Leaf());","SHP3045")]
    [InlineData("bool?[] a=new bool?[0];return a.AsSpan().IndexOfAny(true,false);","SHP3045")]
    [InlineData("int[] a={3};return a.AsSpan().IndexOfAny(true,3);","SHP1004")]
    [InlineData("int[] a={3};return a.AsSpan().IndexOfAny(3);","SHP1004")]
    [InlineData("int[] a={3};return a.AsSpan().IndexOfAny(1,2,3,4);","SHP3045")]
    [InlineData("int[] a={3};int needle=3;return a.AsSpan().IndexOfAny(ref needle,3);","SHP3045")]
    [InlineData("int[] a={3};return a.AsSpan().IndexOfAny(wrong:3,value1:5);","SHP3045")]
    [InlineData("int[] a={3};return a.AsSpan().IndexOfAny(value0:3,value0:5);","SHP3045")]
    [InlineData("int[] a={3};return a.AsSpan().IndexOfAny(3,value0:5);","SHP3045")]
    [InlineData("int[] a={3};return a.AsSpan().IndexOfAny(value1:3,5);","SHP3045")]
    [InlineData("int[] a={3};return a.AsSpan().IndexOfAny<int>(3,5);","SHP3045")]
    [InlineData("int[] a={3};ReadOnlySpan<int> s=a;return s.IndexOfAny(Replace(ref a),5);","OWN2002")]
    [InlineData("int[] a={3};ReadOnlySpan<int> s=a;return s.IndexOfAny(3,Replace(ref a));","OWN2002")]
    [InlineData("int[] a={3};return a.AsSpan().IndexOfAny(Mutate(a),5);","OWN2002")]
    [InlineData("int[] a={3};int[] b={5};return Pick(a,b,true).IndexOfAny(Replace(ref a),3);","OWN2002")]
    public void Unsupported_calls_and_source_invalidation_are_rejected(string body,string code)
    {
        var c=FrontendTests.Compile(IndexOfAnyCases.Source(body));Assert.False(c.Success);
        Assert.Contains(c.Diagnostics,d=>d.Code==code);Assert.Throws<InvalidOperationException>(()=>c.EmitLlvm());
    }
    [Theory] [InlineData(0)] [InlineData(1)] [InlineData(2)]
    public void Source_and_both_needles_require_initialization(int missing)
    {
        var location=new SourceLocation("search.sp",1,1);var type=new SpanTypeSymbol(TypeSymbol.Int,true);
        var source=new Slot(0,"source",type,location);var first=new Slot(1,"first",TypeSymbol.Int,location);
        var second=new Slot(2,"second",TypeSymbol.Int,location);var result=new Slot(3,"result",TypeSymbol.Int,location);
        var main=new FunctionSymbol(0,"Main","Program",TypeSymbol.Int,[],location);
        var block=new LirBlock(0){Terminator=new LirReturn(Operand.Int(0),location)};
        foreach(var slot in new[]{source,first,second}.Where(s=>s.Id!=missing))block.Instructions.Add(new LirDefault(slot,location));
        block.Instructions.Add(new LirIndexOfAny(result,new(source,[]),Operand.From(first),Operand.From(second),location));
        var diagnostics=new DiagnosticBag();DefiniteAssignment.Check(new([new(main,[source,first,second,result],[block])],main,[]),diagnostics);
        Assert.Contains(diagnostics.Items,d=>d.Code=="SHP2001");
    }
    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Guarded_pages_full_code_units_and_first_match_are_read_only(bool optimize)
    {
        var c=Compilation.CreateLibrary(new SourceFile("search.sp","""
            using System;
            static class Api {
                public static int Char(ReadOnlySpan<char> source,int a,int b)=>source.IndexOfAny((char)a,(char)b);
                public static int Byte(ReadOnlySpan<byte> source,int a,int b)=>source.IndexOfAny((byte)a,(byte)b);
            }
            """));
        Assert.True(c.Success,string.Join("\n",c.Diagnostics));using var directory=new TestDirectory();
        var build=await NativeBuild.BuildLibraryAsync(c,Path.Combine(directory.Path,"search.dll"),[new("chars","Api.Char"),new("bytes","Api.Byte")],optimize);
        Assert.False(NativeCpuStartup.NeedsInitialization(build.ObjectPath));
        nint module=NativeLibrary.Load(build.LibraryPath);
        try
        {
            var chars=Marshal.GetDelegateForFunctionPointer<Search>(NativeLibrary.GetExport(module,"chars"));
            var bytes=Marshal.GetDelegateForFunctionPointer<Search>(NativeLibrary.GetExport(module,"bytes"));
            foreach(var (search,width,alphabet) in new[]{(chars,2,65536),(bytes,1,256)})
            {
                Assert.Equal(-1,search(0,0,0,1));
                int page=Environment.SystemPageSize;nint storage=VirtualAlloc(0,(nuint)(page*3),0x3000,0x04);Assert.NotEqual(0,storage);
                try
                {
                    Assert.True(VirtualProtect(storage,(nuint)page,0x01,out _));
                    Assert.True(VirtualProtect(storage+page*2,(nuint)page,0x01,out _));
                    foreach(int length in new[]{0,1,2,3,4,5,7,8,9,15,16,17,31,32,33,63,64,65,127,128,129,257,page/width})
                    foreach(bool atEnd in new[]{false,true})
                    {
                        nint data=storage+page+(atEnd?page-length*width:0);
                        Assert.True(VirtualProtect(storage+page,(nuint)page,0x04,out _));
                        for(int i=0;i<length*width;i++)Marshal.WriteByte(data,i,0x81);
                        var original=new byte[length*width];Marshal.Copy(data,original,0,original.Length);
                        Assert.True(VirtualProtect(storage+page,(nuint)page,0x02,out _));
                        Assert.Equal(-1,search(data,length,0,alphabet-1));
                        for(int i=0;i<length;i++)
                        {
                            Assert.True(VirtualProtect(storage+page,(nuint)page,0x04,out _));
                            if(width==2)Marshal.WriteInt16(data,i*2,unchecked((short)(alphabet-1)));else Marshal.WriteByte(data,i,255);
                            Assert.True(VirtualProtect(storage+page,(nuint)page,0x02,out _));
                            Assert.Equal(i,search(data,length,0,alphabet-1));Assert.Equal(i,search(data,length,alphabet-1,0));
                            Assert.Equal(i,search(data,length,alphabet-1,alphabet-1));
                            // The second match must not hide the earlier one, including across chunks.
                            if(i+1<length)
                            {
                                Assert.True(VirtualProtect(storage+page,(nuint)page,0x04,out _));
                                if(width==2)Marshal.WriteInt16(data,(length-1)*2,0);else Marshal.WriteByte(data,length-1,0);
                                Assert.True(VirtualProtect(storage+page,(nuint)page,0x02,out _));
                                Assert.Equal(i,search(data,length,0,alphabet-1));
                            }
                            Assert.True(VirtualProtect(storage+page,(nuint)page,0x04,out _));
                            for(int j=0;j<width;j++){Marshal.WriteByte(data,i*width+j,0x81);Marshal.WriteByte(data,(length-1)*width+j,0x81);}
                            Assert.True(VirtualProtect(storage+page,(nuint)page,0x02,out _));
                        }
                        var actual=new byte[original.Length];Marshal.Copy(data,actual,0,actual.Length);Assert.Equal(original,actual);
                    }
                    // The complete alphabet is checked in a full vector and a scalar tail, at a non-vector-aligned address.
                    nint sample=storage+page+width;int lanes=16/width;
                    Assert.True(VirtualProtect(storage+page,(nuint)page,0x04,out _));
                    for(int code=0;code<alphabet;code++)
                    {
                        int other=(code+1)%alphabet;
                        for(int i=0;i<lanes+1;i++)
                            if(width==2)Marshal.WriteInt16(sample,i*2,unchecked((short)other));else Marshal.WriteByte(sample,i,(byte)other);
                        if(width==2){Marshal.WriteInt16(sample,(lanes-1)*2,unchecked((short)code));Marshal.WriteInt16(sample,lanes*2,unchecked((short)code));}
                        else{Marshal.WriteByte(sample,lanes-1,(byte)code);Marshal.WriteByte(sample,lanes,(byte)code);}
                        Assert.Equal(lanes-1,search(sample,lanes+1,code,code));
                        Assert.Equal(0,search(sample+lanes*width,1,code,code));
                        Assert.Equal(-1,search(sample,lanes-1,code,code));
                    }
                    if(width==2)
                    {
                        // Every simultaneous UTF-16 lane mask, after zero or one missing chunk.
                        // Partial byte matches must not count; a tail match must lose to any earlier lane.
                        foreach(int prefix in new[]{0,8})
                        for(int mask=0;mask<256;mask++)
                        {
                            int length=prefix+9,expected=prefix+8;
                            for(int i=0;i<length;i++)Marshal.WriteInt16(sample,i*2,unchecked((short)0x8181));
                            for(int lane=0;lane<8;lane++)if((mask&(1<<lane))!=0)
                            {
                                Marshal.WriteInt16(sample,(prefix+lane)*2,(short)(lane%2==0?0x0081:0x0100));
                                expected=Math.Min(expected,prefix+lane);
                            }
                            Marshal.WriteInt16(sample,(length-1)*2,0x0081);
                            Assert.Equal(expected,search(sample,length,0x0081,0x0100));
                            Assert.Equal(expected,search(sample,length,0x0100,0x0081));
                        }
                    }
                    Assert.Equal(-1,search(storage,0,0,1));Assert.Equal(-1,search(storage+page*2,0,0,1));
                }
                finally{Assert.True(VirtualFree(storage,0,0x8000));}
            }
        }
        finally{NativeLibrary.Free(module);}
    }
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Search(nint source,int length,int a,int b);
    [DllImport("kernel32",SetLastError=true)] private static extern nint VirtualAlloc(nint address,nuint size,uint type,uint protection);
    [DllImport("kernel32",SetLastError=true)] private static extern bool VirtualProtect(nint address,nuint size,uint protection,out uint old);
    [DllImport("kernel32",SetLastError=true)] private static extern bool VirtualFree(nint address,nuint size,uint type);
}

using System.Reflection.PortableExecutable;
using System.Runtime.InteropServices;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class SequenceEqualTests
{
    [Theory] [MemberData(nameof(SequenceEqualCases.All),MemberType=typeof(SequenceEqualCases))]
    public void Values_and_lifetimes_match_csharp(string name,string source,int expected,int allocations)
    {
        _=name;Assert.Equal(expected,CSharpDifferentialTests.ExecuteCSharp(source));
        var c=FrontendTests.Compile(source);Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        var result=c.InterpretWithResources();Assert.Equal(expected,result.ExitCode);
        Assert.Equal(allocations,result.AllocationCount);Assert.Equal(allocations,result.DropCount);
    }
    [WindowsTheory] [MemberData(nameof(SequenceEqualCases.Native),MemberType=typeof(SequenceEqualCases))]
    public async Task Native_values_match(string name,string source,int expected,int allocations,bool optimize)
    {
        _=allocations;var c=FrontendTests.Compile(source);Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        using var directory=new TestDirectory();var build=await NativeBuild.BuildAsync(c,Path.Combine(directory.Path,name+".exe"),optimize);
        Assert.Equal(expected,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }
    [Theory]
    [InlineData("Pair[] a=new Pair[0];return a.AsSpan().SequenceEqual(a)?1:0;","SHP3037")]
    [InlineData("Leaf[] a=new Leaf[0];return a.AsSpan().SequenceEqual(a)?1:0;","SHP3037")]
    [InlineData("bool?[] a=new bool?[0];return a.AsSpan().SequenceEqual(a)?1:0;","SHP3037")]
    [InlineData("int[] a={3};byte[] b={3};return a.AsSpan().SequenceEqual(b)?1:0;","SHP1004")]
    [InlineData("int[] a={3};return a.AsSpan().SequenceEqual()?1:0;","SHP3037")]
    [InlineData("int[] a={3};return a.AsSpan().SequenceEqual(ref a)?1:0;","SHP3037")]
    [InlineData("int[] a={3};return a.AsSpan().SequenceEqual(wrong:a)?1:0;","SHP3037")]
    [InlineData("int[] a={3};a.AsSpan().SequenceEqual(a);return 0;","OWN2002")]
    [InlineData("int[] a={3};ReadOnlySpan<int> s=a;return s.SequenceEqual(Replace(ref a))?1:0;","OWN2002")]
    [InlineData("int[] a={3};ReadOnlySpan<int> s=a;return s.SequenceEqual(Mutate(a))?1:0;","OWN2002")]
    [InlineData("int[] a={3};int[] b={5};return Pick(a,b,true).SequenceEqual(Replace(ref a))?1:0;","OWN2002")]
    public void Unsupported_types_and_source_invalidation_are_rejected(string body,string code)
    {
        var c=FrontendTests.Compile(SequenceEqualCases.Source(body));Assert.False(c.Success);
        Assert.Contains(c.Diagnostics,d=>d.Code==code);Assert.Throws<InvalidOperationException>(()=>c.EmitLlvm());
    }
    [Theory] [InlineData(false)] [InlineData(true)]
    public void Both_handles_require_initialization(bool leftInitialized)
    {
        var location=new SourceLocation("equal.sp",1,1);var type=new SpanTypeSymbol(TypeSymbol.Char,true);
        var left=new Slot(0,"left",type,location);var right=new Slot(1,"right",type,location);var result=new Slot(2,"result",TypeSymbol.Bool,location);
        var main=new FunctionSymbol(0,"Main","Program",TypeSymbol.Int,[],location);
        var block=new LirBlock(0){Terminator=new LirReturn(Operand.Int(0),location)};
        block.Instructions.Add(new LirDefault(leftInitialized?left:right,location));
        block.Instructions.Add(new LirSequenceEqual(result,new(left,[]),new(right,[]),location));
        var diagnostics=new DiagnosticBag();DefiniteAssignment.Check(new([new(main,[left,right,result],[block])],main,[]),diagnostics);
        Assert.Contains(diagnostics.Items,d=>d.Code=="SHP2001");
    }
    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public void Actual_memcmp_reference_requires_CPU_startup(bool optimize)
    {
        using var directory=new TestDirectory();var path=Path.Combine(directory.Path,"memcmp.obj");
        NativeLlvm.EmitObject("""
            target triple = "x86_64-pc-windows-msvc"
            declare i32 @memcmp(ptr,ptr,i64)
            define i32 @run(ptr %a,ptr %b,i64 %n) {
              %result = call i32 @memcmp(ptr %a,ptr %b,i64 %n)
              ret i32 %result
            }
            """,path,optimize);
        Assert.True(NativeCpuStartup.NeedsInitialization(path));Assert.NotNull(NativeCpuStartup.Emit(path,true,optimize));
    }
    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Native_full_UTF16_and_guarded_boundaries_are_read_only(bool optimize)
    {
        var c=Compilation.CreateLibrary(new SourceFile("equal.sp","""
            using System;
            static class Api { public static int Equal(ReadOnlySpan<char> left,ReadOnlySpan<char> right)=>left.SequenceEqual(right)?1:0; }
            """));
        Assert.True(c.Success,string.Join("\n",c.Diagnostics));using var directory=new TestDirectory();
        var build=await NativeBuild.BuildLibraryAsync(c,Path.Combine(directory.Path,"equal.dll"),[new("equal","Api.Equal")],optimize);
        using(var pe=new PEReader(File.OpenRead(build.LibraryPath)))Assert.NotEqual(0,pe.PEHeaders.PEHeader!.AddressOfEntryPoint);
        nint module=NativeLibrary.Load(build.LibraryPath);
        try
        {
            var equal=Marshal.GetDelegateForFunctionPointer<Equal>(NativeLibrary.GetExport(module,"equal"));
            Assert.Equal(1,equal(0,0,0,0));
            nint a=Marshal.AllocHGlobal(2),b=Marshal.AllocHGlobal(2);
            try
            {
                for(int code=0;code<65536;code++)
                {
                    Marshal.WriteInt16(a,unchecked((short)code));Marshal.WriteInt16(b,unchecked((short)code));
                    Assert.Equal(1,equal(a,1,b,1));Marshal.WriteInt16(b,unchecked((short)(code+1)));
                    Assert.Equal(0,equal(a,1,b,1));Assert.Equal(unchecked((short)code),Marshal.ReadInt16(a));
                }
            }
            finally{Marshal.FreeHGlobal(a);Marshal.FreeHGlobal(b);}
            int page=Environment.SystemPageSize;nint storage=VirtualAlloc(0,(nuint)(page*6),0x3000,0x04);Assert.NotEqual(0,storage);
            try
            {
                foreach(int index in new[]{0,2,3,5})Assert.True(VirtualProtect(storage+index*page,(nuint)page,0x01,out _));
                foreach(int length in new[]{0,1,2,3,7,8,15,16,17,31,32,33,63,64,65,127,128,257,1024,2048})
                foreach(bool atEnd in new[]{false,true})
                {
                    nint left=storage+page+(atEnd?page-length*2:0),right=storage+page*4+(atEnd?page-length*2:0);
                    Assert.True(VirtualProtect(storage+page,(nuint)page,0x04,out _));Assert.True(VirtualProtect(storage+page*4,(nuint)page,0x04,out _));
                    for(int i=0;i<length;i++){Marshal.WriteInt16(left,i*2,unchecked((short)(i*40503+17)));Marshal.WriteInt16(right,i*2,unchecked((short)(i*40503+17)));}
                    Assert.True(VirtualProtect(storage+page,(nuint)page,0x02,out _));Assert.True(VirtualProtect(storage+page*4,(nuint)page,0x02,out _));
                    Assert.Equal(1,equal(left,length,right,length));Assert.Equal(1,equal(left,length,left,length));
                    Assert.True(VirtualProtect(storage+page*4,(nuint)page,0x04,out _));
                    if(length>0)
                    {
                        foreach(int index in new[]{0,length/2,length-1}.Distinct())
                        {short old=Marshal.ReadInt16(right,index*2);Marshal.WriteInt16(right,index*2,unchecked((short)(old+1)));Assert.Equal(0,equal(left,length,right,length));Marshal.WriteInt16(right,index*2,old);}
                        Assert.Equal(0,equal(left,length,right,length-1));
                        for(int i=0;i<length;i++){short expected=unchecked((short)(i*40503+17));Assert.Equal(expected,Marshal.ReadInt16(left,i*2));Assert.Equal(expected,Marshal.ReadInt16(right,i*2));}
                    }
                }
                // Equal empty ranges and mismatched lengths never read either inaccessible page.
                Assert.Equal(1,equal(storage,0,storage+page*3,0));Assert.Equal(0,equal(storage,1,0,0));Assert.Equal(0,equal(0,0,storage,1));
            }
            finally{Assert.True(VirtualFree(storage,0,0x8000));}
        }
        finally{NativeLibrary.Free(module);}
    }
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Equal(nint left,int length,nint right,int otherLength);
    [DllImport("kernel32",SetLastError=true)] private static extern nint VirtualAlloc(nint address,nuint size,uint type,uint protection);
    [DllImport("kernel32",SetLastError=true)] private static extern bool VirtualProtect(nint address,nuint size,uint protection,out uint old);
    [DllImport("kernel32",SetLastError=true)] private static extern bool VirtualFree(nint address,nuint size,uint type);
}

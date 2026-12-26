using System.Runtime.InteropServices;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class SpanCopyTests
{
    [Theory]
    [MemberData(nameof(SpanCopyCases.All),MemberType=typeof(SpanCopyCases))]
    public void Values_capacity_and_independent_storage_match_csharp(string name,string source,int expected,int allocations)
    {
        _=name;
        Assert.Equal(expected,CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var result=compilation.InterpretWithResources();
        Assert.Equal(expected,result.ExitCode);
        Assert.Equal(allocations,result.AllocationCount);
        Assert.Equal(allocations,result.DropCount);
    }

    [WindowsTheory]
    [MemberData(nameof(SpanCopyCases.Native),MemberType=typeof(SpanCopyCases))]
    public async Task Native_copy_matches_values(string name,string source,int expected,int allocations,bool optimize)
    {
        _=allocations;
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,name+".exe"),optimize);
        Assert.Equal(expected,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }

    [Theory]
    [InlineData("Leaf[] a=new Leaf[0]; Leaf[] b=new Leaf[0]; a.AsSpan().CopyTo(b);return 0;","SHP3036")]
    [InlineData("Entry[] a=new Entry[0]; Entry[] b=new Entry[0]; return a.AsSpan().TryCopyTo(b)?7:0;","SHP3036")]
    [InlineData("string[] a=new string[0]; string[] b=new string[0]; a.AsSpan().CopyTo(b);return 0;","SHP3036")]
    [InlineData("int[] a={3}; ReadOnlySpan<int> b=a; a.AsSpan().CopyTo(b);return 0;","SHP1004")]
    [InlineData("int[] a={3}; byte[] b={7}; a.AsSpan().CopyTo(b);return 0;","SHP1004")]
    [InlineData("int[] a={3}; a.AsSpan().CopyTo();return 0;","SHP3036")]
    [InlineData("int[] a={3}; int[] b={7}; a.AsSpan().TryCopyTo(ref b);return 0;","SHP3036")]
    [InlineData("int[] a={3}; int[] b={7}; a.AsSpan().CopyTo(wrong:b);return 0;","SHP3036")]
    [InlineData("int[] a={3}; int[] b={7}; Span<int> s=a; a=new int[]{5}; s.CopyTo(b);return 0;","OWN2002")]
    [InlineData("int[] a={3}; int[] b={7}; ReadOnlySpan<int> r=b; a.AsSpan().CopyTo(b);return r[0];","OWN2002")]
    [InlineData("int[] a={3}; int[] b={7}; Span<int> s=b; ref int r=ref s[0]; a.AsSpan().CopyTo(s);return r;","OWN2002")]
    [InlineData("int[] a={3,5}; a.AsSpan(0,1).CopyTo(a.AsSpan(1,1));return 0;","OWN2002")]
    [InlineData("int[] a={3,5}; Span<int> s=a; s.Slice(0,1).CopyTo(s.Slice(1,1));return 0;","OWN2002")]
    [InlineData("int[] a={3}; ReadOnlySpan<int> s=a; s.TryCopyTo(a);return 0;","OWN2002")]
    [InlineData("int[] a={3}; ReadOnlySpan<int> s=a; s.CopyTo(Replace(ref a));return 0;","OWN2002")]
    public void Unsupported_elements_targets_and_live_aliases_are_rejected(string body,string code)
    {
        var compilation=FrontendTests.Compile(SpanCopyCases.Source(body));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,d=>d.Code==code);
        Assert.Throws<InvalidOperationException>(()=>compilation.EmitLlvm());
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CopyTo_panics_when_destination_is_short(bool optimize)
    {
        var compilation=FrontendTests.Compile(SpanCopyCases.Source("int[] a={3,5};int[] b={7};a.AsSpan().CopyTo(b);return b[0];"));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Throws<SharpestPanicException>(()=>compilation.Interpret());
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,"short.exe"),optimize);
        Assert.Equal(70,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Both_view_handles_require_initialization(bool sourceInitialized)
    {
        var location=new SourceLocation("copy.sp",1,1);
        var source=new Slot(0,"source",new SpanTypeSymbol(TypeSymbol.Int,true),location);
        var target=new Slot(1,"target",new SpanTypeSymbol(TypeSymbol.Int,false),location);
        var main=new FunctionSymbol(0,"Main","Program",TypeSymbol.Int,[],location);
        var block=new LirBlock(0){Terminator=new LirReturn(Operand.Int(0),location)};
        block.Instructions.Add(new LirDefault(sourceInitialized?source:target,location));
        block.Instructions.Add(new LirSpanCopy(null,new(source,[]),new(target,[]),location));
        var diagnostics=new DiagnosticBag();
        DefiniteAssignment.Check(new([new(main,[source,target],[block])],main,[]),diagnostics);
        Assert.Contains(diagnostics.Items,d=>d.Code=="SHP2001");
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Primitive_preserves_overlap_and_short_destination_bytes(bool optimize)
    {
        // A test-only ABI adapter exercises memmove with overlapping native regions.
        // It does not expose a source-language aliasing exemption or a public export ABI.
        var compilation=FrontendTests.Compile("""
            using System;
            public static class Program {
                public static void Copy(ReadOnlySpan<char> source,Span<char> target)=>source.CopyTo(target);
                public static bool Try(ReadOnlySpan<char> source,Span<char> target)=>source.TryCopyTo(target);
                public static int Main()=>0;
            }
            """);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var ir=compilation.EmitLlvm();
        foreach(var name in new[]{"Copy","Try"})
        {
            int id=compilation.Lir!.Functions.Single(f=>f.Symbol.FullName=="Program."+name).Symbol.Id;
            ir+=$$"""

                define i32 @test_{{name}}(ptr %source, i32 %length, ptr %target, i32 %capacity) {
                  %s0 = insertvalue %sharpest.array poison, ptr %source, 0
                  %s = insertvalue %sharpest.array %s0, i32 %length, 1
                  %t0 = insertvalue %sharpest.array poison, ptr %target, 0
                  %t = insertvalue %sharpest.array %t0, i32 %capacity, 1
                  {{(name=="Try"?"%result = call i1":"call void")}} @s{{id}}(%sharpest.array %s, %sharpest.array %t)
                  {{(name=="Try"?"%wide = zext i1 %result to i32\n  ret i32 %wide":"ret i32 1")}}
                }
                """;
        }
        using var directory=new TestDirectory();
        var toolchain=NativeToolchain.Discover();
        var objectPath=Path.Combine(directory.Path,"copy.obj");
        var libraryPath=Path.Combine(directory.Path,"copy.dll");
        NativeLlvm.EmitObject(ir,objectPath,optimize,compilation.Lir!.LayoutTypes);
        var link=await ProcessRunner.RunAsync(toolchain.LinkerPath,
            ["/nologo","/machine:x64","/dll","/noentry","/nodefaultlib",$"/out:{libraryPath}",objectPath,
                toolchain.Kernel32Path,toolchain.RuntimeLibraryPath!,Path.Combine(Path.GetDirectoryName(toolchain.RuntimeLibraryPath)!,"libvcruntime.lib"),
                "/export:copy=test_Copy","/export:trycopy=test_Try"]);
        Assert.True(link.ExitCode==0,link.StandardOutput+link.StandardError);
        var module=NativeLibrary.Load(libraryPath);
        try
        {
            foreach(var name in new[]{"copy","trycopy"})
            {
                var kernel=Marshal.GetDelegateForFunctionPointer<Transfer>(NativeLibrary.GetExport(module,name));
                Assert.Equal(1,kernel(0,0,0,0));
                foreach(int sourceOffset in new[]{0,1,7})
                foreach(int targetOffset in new[]{0,1,7})
                foreach(int length in new[]{0,1,7,31,257})
                foreach(bool insufficient in new[]{false,true})
                {
                    if(insufficient&&(length==0||name=="copy"))continue;
                    int capacity=insufficient?length-1:length+3;
                    var actual=Enumerable.Range(0,300).Select(i=>(char)unchecked(i*40503+17)).ToArray();
                    var expected=(char[])actual.Clone();
                    if(!insufficient)Array.Copy(expected,sourceOffset,expected,targetOffset,length);
                    var pin=GCHandle.Alloc(actual,GCHandleType.Pinned);
                    try{Assert.Equal(insufficient?0:1,kernel(pin.AddrOfPinnedObject()+sourceOffset*2,length,pin.AddrOfPinnedObject()+targetOffset*2,capacity));}
                    finally{pin.Free();}
                    Assert.Equal(expected,actual);
                }
            }
        }
        finally{NativeLibrary.Free(module);}
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Transfer(nint source,int length,nint target,int capacity);
}

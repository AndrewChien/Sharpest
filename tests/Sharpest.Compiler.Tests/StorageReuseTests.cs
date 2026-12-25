using System.Runtime.InteropServices;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class StorageReuseTests
{
    [WindowsTheory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task Private_selected_objects_preserve_results_and_eliminate_release_allocations(bool rebuild, bool optimize)
    {
        var source = Source(rebuild ? "Node oldLeft=r.Left; Node oldRight=r.Right; r.Left=Make((oldLeft.Value*17+i)&65535); r.Right=Make((oldRight.Value+i+3)&65535);"
            : "Node old=r.Left; r.Left=Make((old.Value*17+i)&65535);");
        var compilation = Compilation.CreateLibrary(new SourceFile("reuse.sp", source));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildLibraryAsync(compilation, Path.Combine(directory.Path, "reuse.dll"), [new("run", "Api.Run")], optimize);
        var module = NativeLibrary.Load(build.LibraryPath);
        try
        {
            var run = Marshal.GetDelegateForFunctionPointer<Kernel>(NativeLibrary.GetExport(module, "run"));
            foreach (var count in new[] { -1, 0, 1, 2, 3, 17, 257, 4096 })
            foreach (var seed in new[] { int.MinValue, -17, 0, 7, int.MaxValue })
            {
                long left=seed&65535, right=3, otherLeft=5, otherRight=7;
                for (long i=0; i<count; i++)
                    if ((i&1)==0) { left=(left*17+i)&65535; if(rebuild) right=(right+i+3)&65535; }
                    else { otherLeft=(otherLeft*17+i)&65535; if(rebuild) otherRight=(otherRight+i+3)&65535; }
                Assert.Equal((int)(left^right^otherLeft^otherRight), run(count,seed));
            }
        }
        finally { NativeLibrary.Free(module); }
        var ir = await File.ReadAllTextAsync(Path.ChangeExtension(build.LibraryPath, ".codegen.ll"));
        if (optimize)
        {
            Assert.DoesNotContain("@HeapAlloc", ir);
            Assert.DoesNotContain("@HeapFree", ir);
            Assert.DoesNotContain("alloca ", ir);
        }
        else Assert.Contains("@HeapAlloc", ir);
    }

    [WindowsTheory]
    [InlineData("Node old=r.Left; r.Left=Make(i); sum+=old.Value;", 19)]
    [InlineData("Node old=r.Left; r.Left=Make(i); sum+=old.Value+r.Left.Value;", 25)]
    public async Task Old_payload_reads_after_new_initialization_keep_both_objects_alive(string body, int expected)
    {
        var source=Source(body).Replace("for(int i=0;i<count;i++)", "int sum=0; for(int i=0;i<count;i++)")
            .Replace("return a.Left.Value^a.Right.Value^b.Left.Value^b.Right.Value;", "return sum;");
        var compilation=Compilation.CreateLibrary(new SourceFile("read-old.sp",source));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildLibraryAsync(compilation,Path.Combine(directory.Path,"old.dll"),[new("run","Api.Run")],true);
        var module=NativeLibrary.Load(build.LibraryPath);
        try
        {
            var run=Marshal.GetDelegateForFunctionPointer<Kernel>(NativeLibrary.GetExport(module,"run"));
            Assert.Equal(expected,run(4,13));
        }
        finally { NativeLibrary.Free(module); }
        Assert.Contains("@HeapAlloc",await File.ReadAllTextAsync(Path.ChangeExtension(build.LibraryPath,".codegen.ll")));
    }

    [WindowsTheory]
    [InlineData("ret ptr %p")]
    [InlineData("%bits = ptrtoint ptr %p to i64\n call void @observe(i64 %bits)\n ret ptr null")]
    [InlineData("store ptr %p, ptr @escaped\n ret ptr null")]
    [InlineData("%v = load volatile i32, ptr %p\n call void @observe(i64 7)\n ret ptr null")]
    [InlineData("store volatile i32 7, ptr %p\n ret ptr null")]
    [InlineData("%v = load atomic i32, ptr %p monotonic, align 4\n call void @observe(i64 7)\n ret ptr null")]
    [InlineData("call void @capture(ptr %p)\n ret ptr null")]
    public void Escaping_observable_or_volatile_storage_remains_on_the_heap(string body)
    {
        var ir="""
            declare noalias ptr @sharpest_alloc(i64) allocsize(0) allockind("alloc,zeroed") "alloc-family"="sharpest_alloc"
            declare void @sharpest_drop(ptr allocptr) allockind("free") "alloc-family"="sharpest_alloc"
            declare void @observe(i64)
            declare void @capture(ptr)
            @escaped = global ptr null
            define ptr @probe(i32 %input) {
              %p = call ptr @sharpest_alloc(i64 4)
              store i32 %input, ptr %p
            BODY
            }
            """.Replace("BODY",body);
        using var directory=new TestDirectory();
        var codegen=Path.Combine(directory.Path,"probe.ll");
        NativeLlvm.EmitObject(ir,Path.Combine(directory.Path,"probe.obj"),true,codegenIrPath:codegen);
        Assert.Contains("call",File.ReadAllText(codegen));
        Assert.Contains("@sharpest_alloc(i64 4)",File.ReadAllText(codegen));
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Visible_allocator_observers_prevent_reuse(bool instrument)
    {
        var compilation=FrontendTests.Compile(Source("Node old=r.Left; r.Left=Make((old.Value*17+i)&65535);")
            + "static class Program { static int Main() => Api.Run(4,7); }");
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var ir=compilation.EmitLlvm();
        if(instrument) ir=OwnerNativeTests.Instrument(ir);
        using var directory=new TestDirectory();
        var codegen=Path.Combine(directory.Path,"observed.ll");
        NativeLlvm.EmitObject(ir,Path.Combine(directory.Path,"observed.obj"),true,codegenIrPath:codegen);
        if(instrument) Assert.Contains("@HeapAlloc",File.ReadAllText(codegen));
        else Assert.DoesNotContain("@HeapAlloc",File.ReadAllText(codegen));
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Dynamic_empty_and_nonempty_buffers_survive_early_returns_and_shared_cleanup(bool optimize)
    {
        var source = """
            using System;
            struct Buffers { public int[] Left; public int[] Right; }
            public static class Api {
                static Buffers Build(int count, int seed) {
                    int[] left = new int[count], right = new int[count & 3];
                    for (int i=0; i<left.Length; i++) left[i]=(seed+i*17)&1023;
                    for (int i=0; i<right.Length; i++) right[i]=(seed-i*3)&1023;
                    return new Buffers { Left=left, Right=right };
                }
                static int Sum(ReadOnlySpan<int> values) {
                    int sum=0;
                    for (int i=0; i<values.Length; i++) sum+=values[i];
                    return sum;
                }
                public static int Run(int count, int seed) {
                    var first=Build(count,seed);
                    int sum=Sum(first.Left)+Sum(first.Right);
                    if ((seed&1)==0) return sum;
                    var second=Build((count+1)&3,seed+7);
                    return sum+Sum(second.Left)+Sum(second.Right);
                }
            }
            """;
        var compilation=Compilation.CreateLibrary(new SourceFile("nullable-cleanup.sp",source));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildLibraryAsync(compilation,Path.Combine(directory.Path,"nullable.dll"),[new("run","Api.Run")],optimize);
        var module=NativeLibrary.Load(build.LibraryPath);
        try
        {
            var run=Marshal.GetDelegateForFunctionPointer<Kernel>(NativeLibrary.GetExport(module,"run"));
            foreach(var count in new[] { 0,1,2,3,4,7,16,257 })
            foreach(var seed in new[] { -17,0,7,31,1023 })
            {
                int Sum(int n,int value) => Enumerable.Range(0,n).Sum(i=>(value+i*17)&1023)
                    +Enumerable.Range(0,n&3).Sum(i=>(value-i*3)&1023);
                int expected=Sum(count,seed);
                if((seed&1)!=0) expected+=Sum((count+1)&3,seed+7);
                Assert.Equal(expected,run(count,seed));
            }
        }
        finally { NativeLibrary.Free(module); }
        var ir=await File.ReadAllTextAsync(Path.ChangeExtension(build.LibraryPath,".codegen.ll"));
        if(optimize) Assert.DoesNotMatch(@"call (?:fastcc )?void @sharpest_drop\(",ir);
    }

    private static string Source(string body)=>"""
        class Node { public int Value; }
        struct Pair { public Node Left; public Node Right; }
        public static class Api {
            static Node Make(int v) => new() { Value=v };
            static Pair NewPair(int l,int r) => new() { Left=Make(l),Right=Make(r) };
            public static int Run(int count,int seed) {
                Pair a=NewPair(seed&65535,3); Pair b=NewPair(5,7);
                for(int i=0;i<count;i++) {
                    ref Pair r=ref((i&1)==0?ref a:ref b);
                    BODY
                }
                return a.Left.Value^a.Right.Value^b.Left.Value^b.Right.Value;
            }
        }
        """.Replace("BODY",body);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Kernel(int count,int seed);
}

using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ArrayInitializationTests
{
    public static IEnumerable<object[]> Cases()
    {
        yield return ["full", "int[] a=new int[n]; for(int i=0;i<n;i++) a[i]=seed+i; return Sum(a);", true];
        yield return ["length", "int[] a=new int[n+4]; for(int i=0;i<a.Length;i++) { a[i]=seed+i; } return Sum(a);", true];
        yield return ["suffix", "int[] a=new int[n+2]; for(int i=0;i<n;i++) a[i]=seed+i; a[n]=7; a[n+1]=9; return Sum(a);", true];
        yield return ["char", "char[] a=new char[n]; for(int i=0;i<n;++i) a[i]=(char)(seed+i); return a.Length==0?0:a[n-1];", true];
        yield return ["byte", "byte[] a=new byte[n]; for(int i=0;i<n;i++) a[i]=(byte)(seed+i); return a.Length==0?0:a[n-1];", true];
        yield return ["bool", "bool[] a=new bool[n]; for(int i=0;i<n;i++) a[i]=(i&1)==0; return a.Length==0?0:a[n-1]?1:2;", true];
        yield return ["constant", "int[] a=new int[3]; for(int i=0;i<3;i++) a[i]=seed+i; return Sum(a);", true];
        yield return ["empty", "int[] a=new int[0]; for(int i=0;i<0;i++) a[i]=1; return a.Length;", true];
        yield return ["partial", "int[] a=new int[n+1]; for(int i=0;i<n;i++) a[i]=seed+i; return Sum(a);", false];
        yield return ["read-before", "int[] a=new int[n]; int before=n>0?a[0]:0; for(int i=0;i<n;i++) a[i]=seed+i; return before+Sum(a);", false];
        yield return ["read-in-loop", "int[] a=new int[n]; for(int i=0;i<n;i++) a[i]=a[i]+seed; return Sum(a);", false];
        yield return ["compound", "int[] a=new int[n]; for(int i=0;i<n;i++) a[i]+=seed; return Sum(a);", false];
        yield return ["break", "int[] a=new int[n]; for(int i=0;i<n;i++) { if(i==2) break; a[i]=seed; } return Sum(a);", false];
        yield return ["continue", "int[] a=new int[n]; for(int i=0;i<n;i++) { if(i==2) continue; a[i]=seed; } return Sum(a);", false];
        yield return ["return", "int[] a=new int[n]; for(int i=0;i<n;i++) { if(i==2) return Sum(a); a[i]=seed; } return Sum(a);", false];
        yield return ["skip", "int[] a=new int[n]; for(int i=0;i<n;i+=2) a[i]=seed; return Sum(a);", false];
        yield return ["changed-bound", "int[] a=new int[n]; for(int i=0;i<n;i++) { n--; a[i]=seed; } return Sum(a);", false];
        yield return ["changed-array", "int[] a=new int[n]; for(int i=0;i<n;i++) { a=new int[n]; a[i]=seed; } return Sum(a);", false];
        yield return ["alias", "int[] a=new int[n]; Span<int> s=a; for(int i=0;i<n;i++) s[i]=seed; return n>0?s[n-1]:0;", false];
        yield return ["call", "int[] a=new int[n]; for(int i=0;i<n;i++) a[i]=Read(a,i); return Sum(a);", false];
        yield return ["suffix-call", "int[] a=new int[n+1]; for(int i=0;i<n;i++) a[i]=seed; a[n]=Read(a,n); return Sum(a);", false];
        yield return ["suffix-read", "int[] a=new int[n+1]; for(int i=0;i<n;i++) a[i]=seed; a[n]=a[n]+7; return Sum(a);", false];
        yield return ["suffix-wrong", "int[] a=new int[n+2]; for(int i=0;i<n;i++) a[i]=seed; a[n]=7; a[n]=9; return Sum(a);", false];
        yield return ["wrong-index", "int[] a=new int[n+1]; for(int i=0;i<n;i++) a[i+1]=seed; return Sum(a);", false];
        yield return ["wrong-start", "int[] a=new int[n]; for(int i=1;i<n;i++) a[i]=seed; return Sum(a);", false];
        yield return ["nullable", "int?[] a=new int?[n]; for(int i=0;i<n;i++) a[i]=seed; return n==0?0:a[n-1].Value;", false];
        yield return ["niche", "bool?[] a=new bool?[n]; for(int i=0;i<n;i++) a[i]=true; return n==0?0:a[n-1].Value?1:2;", false];
        yield return ["niche-default", "bool?[] a=new bool?[n+1]; for(int i=0;i<n;i++) a[i]=true; return a[n].HasValue?1:0;", false];
        yield return ["owned", "Node[] a={new() { Value=3 }}; for(int i=0;i<a.Length;i++) a[i]=new() { Value=seed }; return a[0].Value;", false];
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Closed_initialization_proofs_preserve_csharp_values(string name,string body,bool overwritten)
    {
        _=name;
        var source=Source(body);
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var allocations=compilation.Lir!.Functions.Single(f=>f.Symbol.FullName=="Program.Run").Blocks
            .SelectMany(b=>b.Instructions).OfType<LirNewArray>().ToArray();
        Assert.NotEmpty(allocations);
        Assert.All(allocations,a=>Assert.Equal(overwritten,a.InitializationOverwritten));
        Assert.Equal(CSharpDifferentialTests.ExecuteCSharp(source),compilation.Interpret());
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Poisoned_uninitialized_storage_preserves_complete_and_default_values(bool optimize)
    {
        using var directory=new TestDirectory();
        var toolchain=NativeToolchain.Discover();
        foreach(var item in Cases())
        {
            var name=(string)item[0];var body=(string)item[1];
            var compilation=FrontendTests.Compile(Source(body));
            Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
            var ir=Poison(compilation.EmitLibraryLlvm([new("run","Program.Run")]));
            if((bool)item[2]) Assert.Contains("store volatile i8 -91",ir);
            var stem=Path.Combine(directory.Path,name);
            NativeLlvm.EmitObject(ir,stem+".obj",optimize,compilation.Lir!.LayoutTypes,stem+".codegen.ll");
            var link=await ProcessRunner.RunAsync(toolchain.LinkerPath,["/nologo","/machine:x64","/dll","/noentry","/nodefaultlib",
                "/out:"+stem+".dll",stem+".obj",toolchain.Kernel32Path,toolchain.RuntimeLibraryPath!,
                Path.Combine(Path.GetDirectoryName(toolchain.RuntimeLibraryPath)!,"libvcruntime.lib"),"/export:run=sharpest_export_run"]);
            Assert.True(link.ExitCode==0,link.StandardOutput+link.StandardError);
            var module=NativeLibrary.Load(stem+".dll");
            try
            {
                var run=Marshal.GetDelegateForFunctionPointer<Kernel>(NativeLibrary.GetExport(module,"run"));
                foreach(var n in new[]{0,1,2,7,17,257,4096})
                foreach(var seed in new[]{-17,0,7,1023})
                {
                    var expected=FrontendTests.Compile(Source(body,n,seed)).Interpret();
                    Assert.True(expected==run(n,seed),$"{name}: n={n}, seed={seed}");
                }
            }
            finally { NativeLibrary.Free(module); }
        }
    }

    public static IEnumerable<object[]> Panics()
    {
        foreach(var body in new[]{
            "int n=-1; int[] a=new int[n]; for(int i=0;i<n;i++) a[i]=7; return a.Length;",
            "int n=-1; int[] a=new int[n+2]; for(int i=0;i<n;i++) a[i]=7; a[n]=8; a[n+1]=9; return Sum(a);",
            "int n=-2; int[] a=new int[n+2]; for(int i=0;i<n;i++) a[i]=7; a[n]=8; a[n+1]=9; return Sum(a);",
            "int n=2147483647; int[] a=new int[n+2]; for(int i=0;i<n;i++) a[i]=7; a[n]=8; a[n+1]=9; return Sum(a);",
            "int n=-2147483648; int[] a=new int[n+2]; for(int i=0;i<n;i++) a[i]=7; a[n]=8; a[n+1]=9; return Sum(a);",
            "int n=3; int[] a=new int[n]; for(int i=0;i<n;i++) a[i]=7; return a[n];"})
        foreach(var optimize in new[]{false,true}) yield return [body,optimize];
    }

    [WindowsTheory]
    [MemberData(nameof(Panics))]
    public async Task Length_overflow_and_bounds_keep_their_panic(string body,bool optimize)
    {
        var compilation=FrontendTests.Compile(Source("return 0;").Replace("public static int Main() => Run(7,3);",
            "public static int Main() { "+body+" }"));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Throws<SharpestPanicException>(()=>compilation.Interpret());
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,"panic.exe"),optimize);
        Assert.Equal(70,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }

    internal static string Poison(string ir)
    {
        // Fill every byte returned by the uninitialized allocator, so a missing
        // write cannot accidentally pass because Windows returned zeroed pages.
        return Regex.Replace(ir,@"(define internal noalias ptr @sharpest_alloc_uninit\([^}]+?)  ret ptr %object",match=>
            match.Groups[1].Value.Replace("allockind(\"alloc,uninitialized\")","")+"""
              br label %poison
            poison:
              %p = phi i64 [ 0, %ok ], [ %next, %poison ]
              %byte = getelementptr i8, ptr %object, i64 %p
              store volatile i8 -91, ptr %byte
              %next = add i64 %p, 1
              %more = icmp ult i64 %next, %size
              br i1 %more, label %poison, label %ready
            ready:
              ret ptr %object
            """);
    }

    private static string Source(string body,int n=7,int seed=3)=>"""
        using System;
        class Node { public int Value; }
        public static class Program {
            static int Read(ReadOnlySpan<int> a,int i)=>a[i];
            static int Sum(ReadOnlySpan<int> a) { int sum=0; for(int i=0;i<a.Length;i++) sum+=a[i]; return sum; }
            public static int Run(int n,int seed) { BODY }
            public static int Main() => Run(N,SEED);
        }
        """.Replace("BODY",body).Replace("Run(N,SEED)",$"Run({n},{seed})");

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Kernel(int n,int seed);
}

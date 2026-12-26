using System.Runtime.InteropServices;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ArrayInitializationIncrementTests
{
    public static IEnumerable<object[]> Cases()
    {
        yield return ["prefix-length","int[] a=new int[n]; for(int i=0;i<a.Length;) a[i]=++i; return Digest(a);",true];
        yield return ["postfix-length","int[] a=new int[n]; for(int i=0;i<a.Length;) a[i]=i++; return Digest(a);",true];
        yield return ["prefix-bound","int[] a=new int[n]; for(int i=0;i<n;) a[i]=++i; return Digest(a);",true];
        yield return ["postfix-bound","int[] a=new int[n]; for(int i=0;i<n;) a[i]=i++; return Digest(a);",true];
        yield return ["prefix-suffix","int[] a=new int[n+2]; for(int i=0;i<n;) { a[i]=++i; } a[n]=71; a[n+1]=99; return Digest(a);",true];
        yield return ["postfix-suffix","int[] a=new int[n+2]; for(int i=0;i<n;) a[i]=i++; a[n]=71; a[n+1]=99; return Digest(a);",true];
        yield return ["constant","int[] a=new int[7]; for(int i=0;i<7;) a[i]=++i; return Digest(a);",true];
        yield return ["empty","int[] a=new int[0]; for(int i=0;i<0;) a[i]=i++; return Digest(a);",true];
        yield return ["length-expression","int[] a=new int[n+2]; for(int i=0;i<a.Length;) a[i]=++i; return Digest(a);",true];
        yield return ["double-step","int[] a=new int[n]; for(int i=0;i<n;i++) a[i]=++i; return Digest(a);",false];
        yield return ["double-postfix","int[] a=new int[n]; for(int i=0;i<n;i++) a[i]=i++; return Digest(a);",false];
        yield return ["no-step","int[] a=new int[n]; for(int i=0;i<n;) a[i]=7; return Digest(a);",false];
        yield return ["decrement","int[] a=new int[n]; for(int i=0;i<n;) a[i]=--i; return Digest(a);",false];
        yield return ["compound-step","int[] a=new int[n]; for(int i=0;i<n;) a[i]=(i+=2); return Digest(a);",false];
        yield return ["target-prefix","int[] a=new int[n]; for(int i=0;i<n;) a[++i]=i; return Digest(a);",false];
        yield return ["target-postfix","int[] a=new int[n]; for(int i=0;i<n;) a[i++]=i; return Digest(a);",false];
        yield return ["other-counter","int j=0; int[] a=new int[n]; for(int i=0;i<n;) a[i]=++j; return Digest(a);",false];
        yield return ["changed-bound","int[] a=new int[n]; for(int i=0;i<n;) a[i]=++n; return Digest(a);",false];
        yield return ["compound-store","int[] a=new int[n]; for(int i=0;i<n;) a[i]+=++i; return Digest(a);",false];
        yield return ["extra-body","int[] a=new int[n]; for(int i=0;i<n;) { a[i]=++i; n--; } return Digest(a);",false];
        yield return ["extra-tail","int j=0; int[] a=new int[n]; for(int i=0;i<n;j++) a[i]=++i; return Digest(a);",false];
        yield return ["partial","int[] a=new int[n+2]; for(int i=0;i<n;) a[i]=++i; a[n]=71; return Digest(a);",false];
        yield return ["expression","int[] a=new int[n]; for(int i=0;i<n;) a[i]=++i+1; return Digest(a);",false];
        yield return ["call","int[] a=new int[n]; for(int i=0;i<n;) a[i]=Identity(++i); return Digest(a);",false];
        yield return ["alias","int[] a=new int[n]; Span<int> s=a; for(int i=0;i<s.Length;) s[i]=++i; return Digest(s);",false];
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Exactly_one_rhs_increment_covers_the_preincrement_index(string name,string body,bool proven)
    {
        _=name;
        var compilation=FrontendTests.Compile(Source(body));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var instructions=compilation.Lir!.Functions.Single(f=>f.Symbol.FullName=="Program.Run").Blocks
            .SelectMany(b=>b.Instructions).ToArray();
        Assert.Equal(proven,Assert.Single(instructions.OfType<LirNewArray>()).InitializationOverwritten);
        Assert.Equal(proven?1:0,instructions.OfType<LirElementAddress>().Count(a=>a.BoundsProven));
        if(proven) Assert.Equal(CSharpDifferentialTests.ExecuteCSharp(Source(body)),compilation.Interpret());
    }

    [Fact]
    public void Original_fastenshtein_body_uses_the_proof_without_source_changes()
    {
        var source=new SourceFile("StaticLevenshtein.sp",File.ReadAllText(
            Path.Combine(AppContext.BaseDirectory,"TestInputs","StaticLevenshtein.sp")));
        var compilation=Compilation.CreateLibrary(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var instructions=compilation.Lir!.Functions.SelectMany(f=>f.Blocks).SelectMany(b=>b.Instructions).ToArray();
        Assert.True(Assert.Single(instructions.OfType<LirNewArray>()).InitializationOverwritten);
        Assert.Single(instructions.OfType<LirElementAddress>(),a=>a.BoundsProven);
        Assert.Contains(instructions.OfType<LirElementAddress>(),a=>!a.BoundsProven);
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Captured_addresses_and_full_values_survive_poisoned_native_storage(bool optimize)
    {
        using var directory=new TestDirectory();
        var toolchain=NativeToolchain.Discover();
        foreach(var item in Cases().Where(c=>(bool)c[2]))
        {
            var name=(string)item[0];var body=(string)item[1];
            var compilation=FrontendTests.Compile(Source(body));
            Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
            var ir=ArrayInitializationTests.Poison(compilation.EmitLibraryLlvm([new("run","Program.Run")]));
            if(name!="empty") Assert.Contains("store volatile i8 -91",ir);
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
                {
                    var expected=FrontendTests.Compile(Source(body,n)).Interpret();
                    Assert.Equal(expected,run(n));
                }
            }
            finally { NativeLibrary.Free(module); }
        }
    }

    public static IEnumerable<object[]> Panics()
    {
        foreach(var body in new[]{
            "int[] a=new int[n]; for(int i=0;i<n;) a[i]=++i; return a.Length;",
            "int[] a=new int[n+2]; for(int i=0;i<n;) a[i]=i++; a[n]=71; a[n+1]=99; return Digest(a);",
            "int[] a=new int[n]; for(int i=0;i<n;) a[i]=++i; return a[n];"})
        foreach(var n in new[]{-2,-1,int.MinValue,int.MaxValue,3})
        foreach(var optimize in new[]{false,true})
        {
            // Avoid attempting an enormous otherwise valid allocation.
            if(n==int.MaxValue && !body.Contains("n+2")) continue;
            if(n==3 && !body.Contains("return a[n]")) continue;
            yield return [body,n,optimize];
        }
    }

    [WindowsTheory]
    [MemberData(nameof(Panics))]
    public async Task Negative_suffix_and_overflow_still_panic(string body,int n,bool optimize)
    {
        var compilation=FrontendTests.Compile(Source(body,n));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Throws<SharpestPanicException>(()=>compilation.Interpret());
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,"panic.exe"),optimize);
        Assert.Equal(70,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }

    private static string Source(string body,int n=7)=>"""
        using System;
        public static class Program {
            static int Identity(int x)=>x;
            static int Digest(ReadOnlySpan<int> a) { int v=17; for(int i=0;i<a.Length;i++) v=unchecked(v*31+a[i]); return v; }
            public static int Run(int n) { BODY }
            public static int Main() => Run(N);
        }
        """.Replace("BODY",body).Replace("Run(N)",$"Run({n})");

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Kernel(int n);
}

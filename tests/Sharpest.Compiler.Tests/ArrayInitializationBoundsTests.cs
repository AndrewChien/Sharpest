using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ArrayInitializationBoundsTests
{
    [Theory]
    [MemberData(nameof(ArrayInitializationTests.Cases), MemberType = typeof(ArrayInitializationTests))]
    public void Only_the_proven_loop_store_loses_its_bounds_check(string name,string body,bool proven)
    {
        _=name;
        var compilation=FrontendTests.Compile(Source(body));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var addresses=compilation.Lir!.Functions.Single(f=>f.Symbol.FullName=="Program.Run").Blocks
            .SelectMany(b=>b.Instructions).OfType<LirElementAddress>().ToArray();
        Assert.Equal(proven?1:0,addresses.Count(a=>a.BoundsProven));
        if(proven && name is "suffix" or "char" or "byte" or "bool")
            Assert.Contains(addresses,a=>!a.BoundsProven);
    }

    public static IEnumerable<object[]> Regions()
    {
        yield return ["int[] a=new int[n]; for(int i=0;i<n;i++) a[i]=seed; for(int i=0;i<n;i++) a[i]=seed+1; return Sum(a);",1];
        yield return ["int[] a=new int[n]; for(int i=0;i<n;i++) a[i]=seed; int[] b=new int[n]; for(int i=0;i<n;i++) b[i]=seed+1; return Sum(a)+Sum(b);",2];
        yield return ["int[] a=new int[n+2]; for(int i=0;i<n;i++) a[i]=seed; a[n]=seed; a[n+1]=seed; return a[n];",1];
        yield return ["int[] a=new int[n+2]; for(int i=0;i<a.Length;i++) a[i]=seed; return a[n+1];",1];
        yield return ["int[] a=new int[n]; for(int i=0;i<n;i++) a[i]=(n=0); return a.Length;",0];
        yield return ["int[] a=new int[n]; for(int i=0;i<n;i++) a[i]=i++; return a.Length;",0];
        yield return ["int[] a=new int[n]; for(int i=0;i<n;i++) { a[i]=seed; i++; } return Sum(a);",0];
        yield return ["int[] a=new int[n]; for(int i=0;i<n;i++) { a[i]=seed; n--; } return Sum(a);",0];
        yield return ["int[] a=new int[n]; for(int i=0;i<n;i++) a[i]=seed; n++; return a.Length;",1];
        yield return ["int[] a=new int[n]; for(int i=0;i<n;i++) a[i]=seed; a=new int[n]; return Sum(a);",1];
        yield return ["int[] a=new int[n+2]; for(int i=0;i<n;i++) a[i]=seed; n++; a[n]=seed; a[n+1]=seed; return a.Length;",0];
        yield return ["int[] a=new int[n+2]; for(int i=0;i<n;i++) a[i]=seed; a[n]=seed; return a.Length;",0];
        yield return ["int[] a=new int[n]; for(int i=0;i<=n;i++) a[i]=seed; return a.Length;",0];
        yield return ["int[] a=new int[n+2]; for(int i=0;i<n;i++) a[i]=seed; a[n+1]=seed; a[n]=seed; return a.Length;",0];
        yield return ["int[] a=new int[n]; Span<int> s=a; for(int i=0;i<n;i++) s[^i]=seed; return a.Length;",0];
    }

    [Theory]
    [MemberData(nameof(Regions))]
    public void Proofs_follow_exact_index_nodes_and_closed_regions(string body,int expected)
    {
        var compilation=FrontendTests.Compile(Source(body));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var instructions=compilation.Lir!.Functions.Single(f=>f.Symbol.FullName=="Program.Run").Blocks
            .SelectMany(b=>b.Instructions).ToArray();
        Assert.Equal(expected,instructions.OfType<LirElementAddress>().Count(a=>a.BoundsProven));
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_later_identically_spelled_loop_still_panics(bool optimize)
    {
        var compilation=FrontendTests.Compile(Source("""
            int[] a=new int[n]; for(int i=0;i<n;i++) a[i]=seed;
            for(int i=0;i<=n;i++) a[i]=seed; return Sum(a);
            """));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Throws<SharpestPanicException>(()=>compilation.Interpret());
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,"panic.exe"),optimize);
        Assert.Equal(70,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }

    private static string Source(string body)=>"""
        using System;
        class Node { public int Value; }
        public static class Program {
            static int Read(ReadOnlySpan<int> a,int i)=>a[i];
            static int Sum(ReadOnlySpan<int> a) { int sum=0; for(int i=0;i<a.Length;i++) sum+=a[i]; return sum; }
            public static int Run(int n,int seed) { BODY }
            public static int Main() => Run(7,3);
        }
        """.Replace("BODY",body);
}

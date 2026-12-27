using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class SequenceLoopBoundsTests
{
    public static IEnumerable<object[]> Cases()
    {
        yield return Case("forward","for(int i=0;i<a.Length;i++)sum=(sum*31)^a[i];",0);
        yield return Case("reverse","for(int i=a.Length-1;i>=0;i--)sum=(sum*31)^a[i];",0);
        yield return Case("countdown","for(int i=a.Length;i>0;i--)sum=(sum*31)^a[^i];",1);
        yield return Case("offset","for(int i=0;i<a.Length;i++)sum=(sum*31)^a[^(i+1)];",1);
        yield return Case("multiple-reads","for(int i=0;i<a.Length;i++)sum+=a[i]+a[^(i+1)];",2);
        yield return Case("multiple-writes","for(int i=a.Length;i>0;i--){sum+=a[^i];n^=a[^i];}",2);
        yield return Case("compound","for(int i=0;i<a.Length;i++)sum^=a[^(i+1)];",1);
        yield return Case("conditional","for(int i=0;i<a.Length;i++)sum+=a[i]>0?a[^(i+1)]:a[i];",3);
        yield return Case("span-forward","Span<int> s=a;for(int i=0;i<s.Length;i++)sum+=s[i];",0);
        yield return Case("span-reverse","Span<int> s=a;for(int i=s.Length-1;i>=0;i--)sum+=s[i];",0);
        yield return Case("readonly-countdown","ReadOnlySpan<int> s=a;for(int i=s.Length;i>0;i--)sum+=s[^i];",1);
        yield return Case("slice-offset","ReadOnlySpan<int> s=a;var t=s[0..^0];for(int i=0;i<t.Length;i++)sum+=t[^(i+1)];",1);
        yield return Case("byte","byte[] b=new byte[n];for(int i=0;i<b.Length;i++)sum+=b[^(i+1)];",1);
        yield return Case("char","char[] b=new char[n];for(int i=b.Length;i>0;i--)sum+=b[^i];",1);
        yield return Case("bool","bool[] b=new bool[n];for(int i=b.Length-1;i>=0;i--)sum+=b[i]?1:0;",0);
        yield return Case("single-blocks","for(int i=a.Length;i>0;i--){{sum+=a[^i];}}",1);
        yield return Case("external-bound","for(int i=0;i<n;i++)sum+=a[i];",0);
        yield return Case("inclusive","for(int i=1;i<=a.Length;i++)sum+=a[^i];",0);
        yield return Case("step-two","for(int i=a.Length;i>0;i-=2)sum+=a[^i];",0);
        yield return Case("assignment-step","for(int i=a.Length;i>0;i=i-1)sum+=a[^i];",0);
        yield return Case("zero-index","for(int i=0;i<a.Length;i++)sum+=a[^1];",0);
        yield return Case("normal-countdown","for(int i=a.Length;i>0;i--)sum+=a[i-1];",0);
        yield return Case("other-source","int[] b=new int[n];for(int i=0;i<a.Length;i++)sum+=b[i];",0);
        yield return Case("unrelated-read","int[] b=new int[n];for(int i=0;i<a.Length;i++)sum+=a[i]+b[i];",0);
        yield return Case("call","for(int i=0;i<a.Length;i++)sum+=Read(a,i);",0);
        yield return Case("call-after-read","for(int i=0;i<a.Length;i++){sum+=a[i];Touch(in sum);}",0);
        yield return Case("ref-call","for(int i=0;i<a.Length;i++){sum+=a[i];Tick(ref sum);}",0);
        yield return Case("element-write","for(int i=0;i<a.Length;i++)a[i]=a[i]+1;",0);
        yield return Case("cursor-write","for(int i=0;i<a.Length;i++){sum+=a[i];if(i+1<a.Length)i++;}",0);
        yield return Case("cursor-in-value","for(int i=0;i<a.Length;){sum+=a[i++];}",0);
        yield return Case("break","for(int i=0;i<a.Length;i++){sum+=a[i];break;}",0);
        yield return Case("continue","for(int i=0;i<a.Length;i++){sum+=a[i];continue;}",0);
        yield return Case("branch","for(int i=0;i<a.Length;i++){if(i>0)sum+=a[i];}",0);
        yield return Case("nested-loop","for(int i=0;i<a.Length;i++){for(int j=0;j<1;j++)sum+=a[i];}",0);
        yield return Case("ref-write","ref int r=ref sum;for(int i=0;i<a.Length;i++)r+=a[i];",0);
        yield return Case("source-replacement","for(int i=0;i<a.Length;i++){a=new int[n];sum+=a[i];}",0);
        yield return Case("wrong-start","for(int i=1;i<a.Length;i++)sum+=a[i];",0);
        yield return Case("wrong-end","for(int i=a.Length;i>=1;i--)sum+=a[^i];",0);
    }

    private static object[] Case(string name,string loop,int proven)=>[name,loop,proven];
    private static string Source(string loop,int n=7)=>"""
        using System;
        public static class Program {
            static int[] Data(int n){int[] a=new int[n];for(int i=0;i<n;i++)a[i]=i*17-31;return a;}
            static int Read(ReadOnlySpan<int> s,int i)=>s[i];
            static void Touch(in int n){}
            static void Tick(ref int n){n++;}
            public static int Run(int n){int[] a=Data(n);int sum=7;
        """+loop+"return sum+n;}public static int Main()=>Run("+n+");}";

    [Theory]
    [MemberData(nameof(Cases))]
    public void Scalar_scans_match_csharp_and_unproven_forms_keep_checks(string name,string loop,int proven)
    {
        _=name;
        var compilation=FrontendTests.Compile(Source(loop));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var function=compilation.Lir!.Functions.Single(f=>f.Symbol.FullName=="Program.Run");
        if(proven==0)Assert.DoesNotContain(function.Blocks.SelectMany(b=>b.Instructions).OfType<LirElementAddress>(),a=>a.BoundsProven);
        foreach(var n in new[]{0,1,2,7,17})
        {
            var source=Source(loop,n);
            Assert.Equal(CSharpDifferentialTests.ExecuteCSharp(source),FrontendTests.Compile(source).Interpret());
        }
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Native_loops_match_csharp_for_empty_single_and_multiple_elements(bool optimize)
    {
        using var directory=new TestDirectory();
        foreach(var row in Cases())
        {
            var loop=(string)row[1];
            foreach(var n in new[]{0,1,17})
            {
                var source=Source(loop,n);var expected=CSharpDifferentialTests.ExecuteCSharp(source);
                var compilation=FrontendTests.Compile(source);
                var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,(string)row[0]+n+".exe"),optimize);
                Assert.Equal(expected,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
            }
        }
    }

    public static IEnumerable<object[]> Panics()
    {
        yield return ["for(int i=a.Length;i>0;i--){i=0;sum+=a[^i];}"];
        yield return ["for(int i=0;i<a.Length;i++)sum+=a[^i];"];
        yield return ["for(int i=a.Length-1;i>=0;i--)sum+=a[i+1];"];
        yield return ["for(int i=a.Length;i>0;i--){a=new int[0];sum+=a[^i];}"];
        yield return ["for(int i=0;i<a.Length;i++)sum+=a[^(i+2)];"];
        yield return ["for(int i=0;i<a.Length;i++){sum+=a[i];a=new int[0];sum+=a[i];}"];
    }

    [Theory]
    [MemberData(nameof(Panics))]
    public void Unsafe_variations_retain_checks(string loop)
    {
        var compilation=FrontendTests.Compile(Source(loop));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.DoesNotContain(compilation.Lir!.Functions.Single(f=>f.Symbol.FullName=="Program.Run").Blocks.SelectMany(b=>b.Instructions).OfType<LirElementAddress>(),a=>a.BoundsProven);
        Assert.Throws<SharpestPanicException>(()=>compilation.Interpret());
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Unsafe_variations_panic_before_native_memory_access(bool optimize)
    {
        using var directory=new TestDirectory();int index=0;
        foreach(var row in Panics())
        {
            var compilation=FrontendTests.Compile(Source((string)row[0]));
            var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,$"panic-{index++}.exe"),optimize);
            Assert.Equal(70,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
        }
    }

    public static IEnumerable<(string Source,string[] Events)> ResourceTraces()
    {
        yield return (Source("for(int i=a.Length;i>0;i--)sum+=a[^i];",3),["a1:12","d1"]);
        yield return (Source("ReadOnlySpan<int> s=a;for(int i=0;i<s.Length;i++)sum+=s[^(i+1)];",3),["a1:12","d1"]);
        yield return (Source("for(int i=a.Length-1;i>=0;i--)sum+=a[i];",0),[]);
    }
}

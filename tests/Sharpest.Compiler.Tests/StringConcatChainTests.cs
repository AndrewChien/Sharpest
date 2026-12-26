using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class StringConcatChainTests
{
    public static IEnumerable<object[]> Cases()
    {
        yield return Case("left", "string a=Dynamic();string r=\"A\"+a+\"\\0中\";return r==\"AA中😀\\0中\"?7:0;", 2);
        yield return Case("right", "string a=Dynamic();string r=a+(\"B\"+a);return r==\"A中😀BA中😀\"?7:0;", 2);
        yield return Case("balanced", "string a=Dynamic();string r=(a+\"B\")+(\"C\"+a);return r==\"A中😀BCA中😀\"?7:0;", 2);
        yield return Case("three_owners", "string a=Dynamic(),b=Dynamic(),c=Dynamic();string r=a+b+c;return r.ByteLength==24&&a.ByteLength+b.ByteLength+c.ByteLength==24?7:0;", 4);
        yield return Case("repeated", "string a=Dynamic();string r=a+a+a+a;return r.ByteLength==32&&a.ByteLength==8?7:0;", 2);
        yield return Case("empty", "string a=default;string r=a+a+a;return r.ByteLength==0?7:0;", 0);
        yield return Case("independent", "string e=default,a=Dynamic();string r=e+e+a;a=\"Z\";return r==\"A中😀\"&&a==\"Z\"?7:0;", 2);
        yield return Case("borrowed", "string a=Dynamic();string r=JoinThree(a,a,a);return r.ByteLength==24&&a.ByteLength==8?7:0;", 2);
        yield return Case("fields", "TextPair p=new(){Left=Dynamic(),Right=\"B\"};string r=p.Left+p.Right+p.Left;return r==\"A中😀BA中😀\"&&p.Left.ByteLength==8?7:0;", 2);
        yield return Case("array", "string[] a={Dynamic()};string r=a[0]+\"B\"+a[0];return r==\"A中😀BA中😀\"&&a[0].ByteLength==8?7:0;", 3);
        yield return Case("list", "List<string> a=new(1);a.Add(Dynamic());string r=a[0]+\"B\"+a[0];return r==\"A中😀BA中😀\"&&a[0].ByteLength==8?7:0;", 3);
        yield return Case("mutation_barrier", "string a=Dynamic();string r=(a+\"B\")+Mutate(ref a);return r==\"A中😀BC\"&&a==\"B\"?7:0;", 3);
        yield return Case("move_barrier", "string a=Dynamic();string r=(a+\"B\")+Echo(a);return r==\"A中😀BA中😀\"?7:0;", 3);
        yield return Case("assignment_barrier", "string a=Dynamic();string r=(a+\"B\")+(a=\"C\");return r==\"A中😀BC\"&&a==\"C\"?7:0;", 3);
        yield return Case("left_segment", "string a=Dynamic();string r=(\"A\"+a+\"B\")+Mutate(ref a);return r==\"AA中😀BC\"&&a==\"B\"?7:0;", 3);
        yield return Case("right_segment", "int n=0;string a=Dynamic();string r=Mark(ref n,1)+(a+\"B\"+a);return r==\"AA中😀BA中😀\"&&n==1?7:0;", 3);
        yield return Case("index_barrier", "int n=0;string[] a={\"A\",\"中\"};string r=a[Next(ref n)]+\"B\"+a[Next(ref n)];return r==\"AB中\"&&n==2?7:0;", 3);
        yield return Case("view", "string a=Dynamic();var b=a.AsBytes();string r=a+\"B\"+a;return b[0]==65&&r.ByteLength==17?7:0;", 2);
        yield return Case("temporary_view", "string a=Dynamic();return (\"A\"+a+\"B\").AsBytes()[0]==65?7:0;", 2);
        yield return Case("binary_control", "string a=Dynamic();string r=a+\"B\";return r.ByteLength==9?7:0;", 2);
    }

    private static object[] Case(string name,string body,int allocations) => [name,StringConcatCases.Source(body,"""
        static string JoinThree(in string a,in string b,in string c) => a+b+c;
        static int Next(ref int n) { int result=n;n++;return result; }
        """),allocations];

    [Theory]
    [MemberData(nameof(Cases))]
    public void Reference_preserves_values_and_eliminates_intermediate_buffers(string name,string source,int allocations)
    {
        _=name;
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var result=compilation.InterpretWithResources();
        Assert.Equal(7,result.ExitCode);
        Assert.Equal(allocations,result.AllocationCount);
        Assert.Equal(allocations,result.DropCount);
    }

    public static IEnumerable<object[]> Native() => Cases().SelectMany(c=>new[]{false,true}.Select(o=>c.Append((object)o).ToArray()));

    [WindowsTheory]
    [MemberData(nameof(Native))]
    public async Task Native_preserves_values_and_effect_boundaries(string name,string source,int allocations,bool optimize)
    {
        _=allocations;
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,name+".exe"),optimize);
        Assert.Equal(7,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }

    [Theory]
    [InlineData("string a=Dynamic();string moved=a;string r=a+\"B\"+\"C\";return 0;","OWN2001")]
    [InlineData("string a=Dynamic();string r=a+(a+Echo(a));return 0;","OWN2002")]
    [InlineData("string a=Dynamic();var b=a.AsBytes();a=a+\"B\"+a;return b[0];","OWN2002")]
    [InlineData("string a=Dynamic();string r=a+(a=\"B\")+\"C\";return 0;","OWN2002")]
    public void Fusion_keeps_ownership_rejections(string body,string code)
    {
        var compilation=FrontendTests.Compile(StringConcatCases.Source(body));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,d=>d.Code==code);
        Assert.Throws<InvalidOperationException>(()=>compilation.EmitLlvm());
    }

    internal static IEnumerable<(string Source,string[] Events)> ResourceTraces()
    {
        yield return (StringConcatCases.Source("string a=Dynamic();string r=\"A\"+a+\"B\";return r.ByteLength;"),["a1:8","a2:10","d2","d1"]);
        yield return (StringConcatCases.Source("string a=Dynamic();string r=a+a+a;return r.ByteLength;"),["a1:8","a2:24","d2","d1"]);
        yield return (StringConcatCases.Source("string a=default;string r=a+a+a;return r.ByteLength;"),[]);
        yield return (StringConcatCases.Source("string a=Dynamic();string r=(a+\"B\")+Mutate(ref a);return r.ByteLength;"),["a1:8","a2:9","d1","a3:10","d2","d3"]);
        yield return (StringConcatCases.Source("string a=Dynamic();string r=(\"A\"+a+\"B\")+Mutate(ref a);return r.ByteLength;"),["a1:8","a2:10","d1","a3:11","d2","d3"]);
    }
}

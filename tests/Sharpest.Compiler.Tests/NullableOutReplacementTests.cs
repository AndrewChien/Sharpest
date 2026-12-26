using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class NullableOutReplacementTests
{
    public static IEnumerable<object[]> Cases()
    {
        yield return ["clear", "value=null;", "Fill(out value,0);", 1];
        yield return ["replace-twice", "value=null;value=new Owner { Data=new int[]{7} };value=null;", "Fill(out value,0);", 2];
        yield return ["loop", "value=null;for(int i=0;i<3;i++)value=new Owner { Data=new int[]{i} };value=null;", "Fill(out value,0);", 4];
        yield return ["branch-left", "if(which==0)value=null;else value=new Owner { Data=new int[]{7} };value=null;", "Fill(out value,0);", 1];
        yield return ["branch-right", "if(which==0)value=null;else value=new Owner { Data=new int[]{7} };value=null;", "Fill(out value,1);", 2];
        yield return ["alias", "value=null;ref Owner? alias=ref value;alias=new Owner { Data=new int[]{7} };value=null;", "Fill(out value,0);", 2];
        yield return ["forward", "Forward(out value);value=null;", "Fill(out value,0);", 2];
        yield return ["local-prefix", "Owner? local=null;value=null;", "Fill(out value,0);", 1];
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void First_and_later_output_writes_preserve_values_and_resources(string name,string body,string call,int allocations)
    {
        _=name;
        var source=Source(body,call);
        Assert.Equal(0,CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var result=compilation.InterpretWithResources();
        Assert.Equal(0,result.ExitCode);
        Assert.Equal(allocations,result.AllocationCount);
        Assert.Equal(allocations,result.DropCount);
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Native_outputs_preserve_replacements_branches_aliases_and_forwarding(bool optimize)
    {
        using var directory=new TestDirectory();
        foreach(var item in Cases())
        {
            var compilation=FrontendTests.Compile(Source((string)item[1],(string)item[2]));
            Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
            var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,item[0]+".exe"),optimize);
            Assert.Equal(0,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
        }
    }

    internal static IEnumerable<(string Source,string[] Events)> ResourceTraces()
    {
        yield return (Source("value=null;","Fill(out value,0);"),["a1:8","d1"]);
        yield return (Source("value=null;value=new Owner { Data=new int[]{7} };value=null;","Fill(out value,0);"),["a1:8","d1","a2:4","d2"]);
        yield return (Source("Forward(out value);value=null;","Fill(out value,0);"),["a1:8","d1","a2:4","d2"]);
    }

    private static string Source(string body,string call)=>"""
        using System;
        struct Owner { public int[] Data; }
        static class Program {
            static void Forward(out Owner? value) { value=new Owner { Data=new int[]{7} }; }
            static void Fill(out Owner? value,int which) {BODY}
            public static int Main() {
                Owner? value=new Owner { Data=new int[]{1,2} };
                CALL
                return value is null?0:1;
            }
        }
        """.Replace("BODY",body).Replace("CALL",call);
}

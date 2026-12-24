using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public static class StringConcatCases
{
    public static string Source(string body,string helpers="") => StringCases.Source(body,"""
        static string Mark(ref int order,int digit) { order=order*10+digit; return digit==1 ? "A" : "中"; }
        static string Join(in string a,in string b) => a+b;
        static string Mutate(ref string a) { a="B"; return "C"; }
        static ref string Identity(ref string a) => ref a;
        """+helpers);

    public static IEnumerable<object[]> All()
    {
        yield return Case("literals","string s=\"A\"+\"中😀\"; return s==\"A中😀\" ? Read(s) : 0;",11);
        yield return Case("empty","string a=default,b=\"\"; string c=a+b; return c==\"\" && a==b ? 7 : 0;",7);
        yield return Case("empty_left","string a=Dynamic(); string b=default(string)+a; return a==b ? Read(a)+Read(b) : 0;",22);
        yield return Case("empty_right","string a=Dynamic(); string b=a+\"\"; return a==b ? Read(a)+Read(b) : 0;",22);
        yield return Case("self","string a=Dynamic(); string b=a+a; return Read(a)+Read(b);",33);
        yield return Case("self_replace","string a=Dynamic(); a=a+a; return Read(a);",22);
        yield return Case("separate_owners","string a=Dynamic(); string b=a+\"B\"; a=\"C\"; return b==\"A中😀B\" ? Read(a)+Read(b) : 0;",15);
        yield return Case("temporaries","return Read(Dynamic()+Dynamic());",22);
        yield return Case("chain","string s=\"A\"+\"中\"+\"😀\"; return Read(s);",11);
        yield return Case("right_nested","string s=\"A\"+(\"中\"+\"😀\"); return Read(s);",11);
        yield return Case("evaluation_order","int n=0; string s=Mark(ref n,1)+Mark(ref n,2); return s==\"A中\" ? n : 0;",12);
        yield return Case("borrowed_inputs","string a=Dynamic(); string b=Join(a,a); return Read(a)+Read(b);",33);
        yield return Case("borrowed_field","TextPair a=new() { Left=Dynamic(),Right=\"B\" }; string s=a.Left+a.Right; return Read(s)+Read(a.Left);",24);
        yield return Case("array_inputs","string[] a={Dynamic(),\"B\"}; string s=a[0]+a[1]; return Read(s)+Read(a[0]);",24);
        yield return Case("list_inputs","List<string> a=new(1); a.Add(Dynamic()); string s=a[0]+a[0]; return Read(s)+Read(a[0]);",33);
        yield return Case("out","string s; s=\"A\"+\"中\"; return Read(s);",6);
        yield return Case("view","string s=Dynamic(); var b=s.AsBytes(); string t=s+\"B\"; return b[0]+Read(t);",78);
        yield return Case("temporary_view","return (Dynamic()+\"B\").AsBytes()[0];",65);
        yield return Case("reference_return","string a=Dynamic(); string b=Identity(ref a)+\"B\"; return Read(a)+Read(b);",24);
        yield return Case("assignment_operand","string a=Dynamic(); string b=(a=\"B\")+\"C\"; return a==\"B\" && b==\"BC\" ? 7 : 0;",7);
        yield return Case("conditional","bool flag=true; string s=(flag ? Dynamic() : \"B\")+\"C\"; return Read(s);",13);
        yield return Case("embedded_nul","string a=\"A\\0\",b=\"中😀\"; string s=a+b; return s==\"A\\0中😀\" ? Read(s) : 0;",13);
        yield return Case("no_normalization","string s=\"e\"+\"\\u0301\"; return s!=\"é\" && s.RuneCount==2 ? 7 : 0;",7);
        yield return Case("loop","string s=default; for(int i=0;i<4;i++) s=s+\"中\"; return Read(s);",16);
        yield return Case("result","var r=Option<string>.Some(Dynamic()+\"B\"); return Read(r.Unwrap());",13);
    }

    private static object[] Case(string name,string body,int expected) => [name,Source(body),expected];
    public static IEnumerable<object[]> Native() => All().SelectMany(c => new[] {false,true}.Select(o => c.Append((object)o).ToArray()));
    public static readonly (string Body,string[] Events)[] ResourceTraces =
    [
        ("string a=default; string b=a+\"\"; return Read(b);",[]),
        ("string a=\"A\"+\"中😀\"; return Read(a);",["a1:8","d1"]),
        ("string a=Dynamic(); string b=a+\"B\"; return Read(a)+Read(b);",["a1:8","a2:9","d2","d1"]),
        ("string a=Dynamic(); string b=a+\"\"; return Read(b);",["a1:8","a2:8","d2","d1"]),
        ("string a=Dynamic(); string b=\"\"+a; return Read(b);",["a1:8","a2:8","d2","d1"]),
        ("string a=Dynamic(); a=a+a; return Read(a);",["a1:8","a2:16","d1","d2"]),
        ("return Read(Dynamic()+Dynamic());",["a1:8","a2:8","a3:16","d3","d2","d1"]),
        ("string a=\"A\"+\"中\"+\"😀\"; return Read(a);",["a1:4","a2:8","d1","d2"]),
        ("string a=default; for(int i=0;i<3;i++) a=a+\"中\"; return Read(a);",["a1:3","a2:6","d1","a3:9","d2","d3"])
    ];
}

public sealed class StringConcatTests
{
    [Theory]
    [MemberData(nameof(StringConcatCases.All),MemberType=typeof(StringConcatCases))]
    public void Reference_concatenation_borrows_inputs(string name,string source,int expected)
    {
        _=name;
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Equal(expected,compilation.Interpret());
    }

    [WindowsTheory]
    [MemberData(nameof(StringConcatCases.Native),MemberType=typeof(StringConcatCases))]
    public async Task Native_concatenation_preserves_content_and_order(string name,string source,int expected,bool optimize)
    {
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,name+".exe"),optimize);
        Assert.Equal(expected,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }

    [Theory]
    [InlineData("string s=Dynamic(); string t=s+Echo(s); return 0;","OWN2002")]
    [InlineData("string s=Dynamic(); string t=s+Mutate(ref s); return 0;","OWN2002")]
    [InlineData("string s=Dynamic(); string t=s+(s=\"B\"); return 0;","OWN2002")]
    [InlineData("string s=Dynamic(); string t=s; string u=s+\"B\"; return 0;","OWN2001")]
    [InlineData("string s=Dynamic(); var b=s.AsBytes(); s=s+\"B\"; return b[0];","OWN2002")]
    [InlineData("string[] a={\"A\"}; string s=a[0]+(a[0]=\"B\"); return 0;","OWN2002")]
    [InlineData("string s=\"A\"+1; return 0;","SHP1004")]
    [InlineData("string s=1+\"A\"; return 0;","SHP1004")]
    [InlineData("string s=\"A\"; s+=\"B\"; return 0;","SHP3024")]
    public void Unsafe_or_undefined_concatenations_are_rejected(string body,string code)
    {
        var compilation=FrontendTests.Compile(StringConcatCases.Source(body));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,d=>d.Code==code);
        Assert.Throws<InvalidOperationException>(()=>compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("static ReadOnlySpan<byte> Bad(in string s) => (s+\"A\").AsBytes();")]
    [InlineData("static ReadOnlySpan<byte> Bad() => (\"A\"+\"B\").AsBytes();")]
    public void Concatenation_views_cannot_escape(string helper)
    {
        var compilation=FrontendTests.Compile(StringConcatCases.Source("return 0;",helper));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,d=>d.Code=="SHP3010");
    }
    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Native_concatenation_matches_independent_scalar_oracle(bool optimize)
    {
        var source=File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"TestInputs","StringConcatKernels.sp"));
        var compilation=Compiler.Compilation.CreateLibrary(new SourceFile("concat.sp",source));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildLibraryAsync(compilation,Path.Combine(directory.Path,"concat.dll"),
            [new("concat","Sharpest.StringBench.ConcatKernels.Concat"),new("self_concat","Sharpest.StringBench.ConcatKernels.Self"),
             new("empty","Sharpest.StringBench.ConcatKernels.Empty"),new("chain","Sharpest.StringBench.ConcatKernels.Chain")],optimize);
        var report=StringConcatProbe.Run(build.LibraryPath,optimize ? "SharpestO2" : "SharpestO0");
        Assert.Equal(2256,report.Outputs.Count);
    }

    [WindowsTheory]
    [InlineData(false,false)]
    [InlineData(true,false)]
    [InlineData(false,true)]
    [InlineData(true,true)]
    public async Task Length_overflow_precedes_allocation_and_allocation_failure_terminates(bool optimize,bool overflow)
    {
        var compilation=FrontendTests.Compile("static class Program { static int Main() { string s=\"A\"+\"B\"; return s.ByteLength; } }");
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var ir=compilation.EmitLlvm();
        const string allocation="%object = call ptr @HeapAlloc(ptr %heap, i32 0, i64 %size)";
        Assert.Contains(allocation,ir);
        var start=ir.IndexOf("define internal noalias ptr @sharpest_alloc_uninit",StringComparison.Ordinal);
        var end=ir.IndexOf("}",start,StringComparison.Ordinal)+1;
        var allocator=ir[start..end].Replace(allocation,"%object = inttoptr i64 0 to ptr")
            .Replace("allockind(\"alloc,uninitialized\") \"alloc-family\"=\"sharpest_alloc\"","");
        if(overflow)
        {
            // Synthetic handles exercise the guard without reserving multi-gigabyte buffers.
            // An attempted allocation must produce a different exit code from overflow.
            allocator=allocator.Replace("@ExitProcess(i32 70)","@ExitProcess(i32 71)");
            ir=ir.Replace("i32 1, i32 0 }","i32 2147483647, i32 0 }");
            Assert.Contains("i32 2147483647, i32 0 }",ir);
        }
        ir=ir[..start]+allocator+ir[end..];
        using var directory=new TestDirectory();
        var obj=Path.Combine(directory.Path,"panic.obj");
        var exe=Path.Combine(directory.Path,"panic.exe");
        NativeLlvm.EmitObject(ir,obj,optimize,compilation.Lir!.LayoutTypes);
        var toolchain=NativeToolchain.Discover();
        var memory=Path.Combine(Path.GetDirectoryName(toolchain.RuntimeLibraryPath)!,"libvcruntime.lib");
        var link=await ProcessRunner.RunAsync(toolchain.LinkerPath,
            ["/nologo","/machine:x64","/subsystem:console","/entry:sharpest_entry","/nodefaultlib",$"/out:{exe}",obj,
             toolchain.Kernel32Path,toolchain.RuntimeLibraryPath!,memory]);
        Assert.Equal(0,link.ExitCode);
        Assert.Equal(70,(await ProcessRunner.RunAsync(exe,[])).ExitCode);
    }

}

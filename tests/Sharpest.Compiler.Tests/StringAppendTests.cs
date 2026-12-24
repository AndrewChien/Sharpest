using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public static class StringAppendCases
{
    public static string Source(string body,string helpers="") => StringCases.Source(body,"""
        static ref string Identity(ref string a) => ref a;
        static string MakeSuffix(in string a) => a.ByteLength==8 ? "B" : "C";
        static string Mutate(ref string a) { a="C"; return "B"; }
        static int Next(ref int order) { order=order*10+1; return 0; }
        static string Mark(ref int order) { order=order*10+2; return "中"; }
        static void Append(ref string a,in string b) { a+=b; }
        """+helpers);
    public static IEnumerable<object[]> All()
    {
        yield return Case("literal","string s=\"A\"; s+=\"中😀\"; return s==\"A中😀\" ? Read(s) : 0;",11);
        yield return Case("default","string s=default; s+=\"A\"; return Read(s);",2);
        yield return Case("empty","string s=default; s+=\"\"; return Read(s);",0);
        yield return Case("dynamic_empty","string s=Dynamic(); s+=\"\"; return Read(s);",11);
        yield return Case("static_self","string s=\"A\"; s+=s; return s==\"AA\" ? 7 : 0;",7);
        yield return Case("empty_self","string s=default; s+=s; return Read(s);",0);
        yield return Case("dynamic_self","string s=Dynamic(); s+=s; return s==\"A中😀A中😀\" ? Read(s) : 0;",22);
        yield return Case("self_reuse","string s=\"A\"; s+=s; s+=s; s+=s; return s==\"AAAAAAAA\" ? Read(s) : 0;",16);
        yield return Case("self_growth","string s=\"A\"; for(int i=0;i<8;i++) s+=s; return Read(s);",512);
        yield return Case("dynamic","string s=Dynamic(); string b=Dynamic(); s+=b; return Read(s)+Read(b);",33);
        yield return Case("temporary","string s=default; s+=Dynamic(); return Read(s);",11);
        yield return Case("rhs_observes_prefix","string s=Dynamic(); s+=MakeSuffix(s); return s==\"A中😀B\" ? 7 : 0;",7);
        yield return Case("borrowed_rhs","string s=Dynamic(); string b=\"B\"; Append(ref s,b); return Read(s)+Read(b);",15);
        yield return Case("result_moves","string s=\"A\"; string b=(s+=\"B\"); return Read(b);",4);
        yield return Case("result_borrows","string s=\"A\"; return Read(s+=\"B\")+Read(s);",8);
        yield return Case("concat_after_append","string s=Dynamic(); s+=\"B\"; string t=s+\"\"; return t==s ? Read(t)+Read(s) : 0;",26);
        yield return Case("view_after_append","string s=Dynamic(); s+=\"B\"; var v=s.AsBytes(); return v.Length+v[8];",75);
        yield return Case("expired_view","string s=Dynamic(); var v=s.AsBytes(); int n=v[0]; s+=\"B\"; return n+Read(s);",78);
        yield return Case("loop","string s=default; for(int i=0;i<200;i++) s+=\"中\"; return Read(s);",800);
        yield return Case("static_prefix_alias","string s=\"A\"; s+=\"AB\"; return s==\"AAB\" ? 7 : 0;",7);
        yield return Case("static_suffix_alias","string s=\"AB\"; s+=\"A\"; return s==\"ABA\" ? 7 : 0;",7);
        yield return Case("nul","string s=\"A\\0\"; s+=\"中😀\"; return s==\"A\\0中😀\" ? Read(s) : 0;",13);
        yield return Case("unicode_combining","string s=\"e\"; s+=\"\\u0301\"; return s!=\"é\" && s.RuneCount==2 ? 7 : 0;",7);
        yield return Case("field","TextPair p=new() { Left=Dynamic(),Right=\"B\" }; p.Left+=p.Right; return Read(p.Left)+Read(p.Right);",15);
        yield return Case("field_self","TextPair p=new() { Left=Dynamic() }; p.Left+=p.Left; return Read(p.Left);",22);
        yield return Case("class","TextBox p=new() { Value=Dynamic() }; p.Value+=\"B\"; return Read(p.Value);",13);
        yield return Case("array","string[] a={Dynamic(),\"B\"}; a[0]+=a[1]; return Read(a[0])+Read(a[1]);",15);
        yield return Case("array_self","string[] a={Dynamic()}; a[0]+=a[0]; return Read(a[0]);",22);
        yield return Case("evaluation_order","int n=0; string[] a={\"A\"}; a[Next(ref n)]+=Mark(ref n); return a[0]==\"A中\" ? n : 0;",12);
        yield return Case("list","List<string> a=new(1); a.Add(Dynamic()); a[0]+=a[0]; return Read(a[0]);",22);
        yield return Case("ref_return","string s=Dynamic(); Identity(ref s)+=\"B\"; return Read(s);",13);
        yield return Case("readonly_last_use","string s=Dynamic(); ref readonly string a=ref s; s+=a; return Read(s);",22);
        yield return Case("field_rhs_write","TextPair p=new() { Left=\"A\",Right=\"B\" }; p.Left+=Mutate(ref p.Right); return p.Left==\"AB\" && p.Right==\"C\" ? 7 : 0;",7);
    }
    private static object[] Case(string name,string body,int expected) => [name,Source(body),expected];
    public static IEnumerable<object[]> Native() => All().SelectMany(c=>new[]{false,true}.Select(o=>c.Append((object)o).ToArray()));
    public static readonly (string Body,string[] Events)[] ResourceTraces =
    [
        ("string s=default; s+=\"\"; return Read(s);",[]),
        ("string s=default; s+=\"A\"; s+=\"B\"; return Read(s);",["a1:8","d1"]),
        ("string s=\"A\"; s+=\"B\"; return Read(s);",["a1:8","d1"]),
        ("string s=Dynamic(); s+=\"B\"; return Read(s);",["a1:8","r1:16","d1"]),
        ("string s=Dynamic(); s+=\"\"; return Read(s);",["a1:8","d1"]),
        ("string s=Dynamic(); s+=s; return Read(s);",["a1:8","r1:16","d1"]),
        ("string s=\"A\"; s+=s; s+=s; return Read(s);",["a1:8","d1"]),
        ("string s=default; for(int i=0;i<15;i++) s+=\"中\"; return Read(s);",["a1:8","r1:16","r1:32","r1:64","d1"]),
        ("string s=default; s+=Dynamic(); return Read(s);",["a1:8","a2:8","d1","d2"]),
        ("string s=Dynamic(); s+=\"B\"; string t=s+\"\"; return Read(t);",["a1:8","r1:16","a2:9","d2","d1"])
    ];
}

public sealed class StringAppendTests
{
    [Theory]
    [MemberData(nameof(StringAppendCases.All),MemberType=typeof(StringAppendCases))]
    public void Reference_preserves_append_content_order_and_ownership(string name,string source,int expected)
    {
        _=name;
        var c=FrontendTests.Compile(source);
        Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        Assert.Equal(expected,c.Interpret());
    }
    [WindowsTheory]
    [MemberData(nameof(StringAppendCases.Native),MemberType=typeof(StringAppendCases))]
    public async Task Native_preserves_append_content_order_and_ownership(string name,string source,int expected,bool optimize)
    {
        var c=FrontendTests.Compile(source);
        Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(c,Path.Combine(directory.Path,name+".exe"),optimize);
        Assert.Equal(expected,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }
    [Theory]
    [InlineData("string s; s+=\"B\"; return 0;","SHP2001")]
    [InlineData("string s=Dynamic(); string t=s; s+=\"B\"; return 0;","OWN2001")]
    [InlineData("string s=Dynamic(); var v=s.AsBytes(); s+=\"B\"; return v[0];","OWN2002")]
    [InlineData("string s=Dynamic(); ref readonly string a=ref s; s+=a; return Read(a);","OWN2002")]
    [InlineData("string s=Dynamic(); s+=Echo(s); return 0;","OWN2002")]
    [InlineData("string s=Dynamic(); s+=Mutate(ref s); return 0;","OWN2002")]
    [InlineData("string s=Dynamic(); s+=(s=\"B\"); return 0;","OWN2002")]
    [InlineData("string s=\"A\"; string t=(s+=\"B\"); return Read(s);","OWN2001")]
    [InlineData("string s=\"A\"; s+=1; return 0;","SHP1004")]
    public void Invalid_append_is_rejected(string body,string code)
    {
        var c=FrontendTests.Compile(StringAppendCases.Source(body));
        Assert.False(c.Success);
        Assert.Contains(c.Diagnostics,d=>d.Code==code);
        Assert.Throws<InvalidOperationException>(()=>c.EmitLlvm());
    }
    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Native_append_matches_independent_text_oracle(bool optimize)
    {
        var source=File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"TestInputs","StringAppendKernels.sp"));
        var c=Compiler.Compilation.CreateLibrary(new SourceFile("append.sp",source));
        Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildLibraryAsync(c,Path.Combine(directory.Path,"append.dll"),
            [new("append","Sharpest.StringBench.AppendKernels.Append"),new("concat_loop","Sharpest.StringBench.AppendKernels.ConcatLoop"),
             new("self_append","Sharpest.StringBench.AppendKernels.SelfAppend"),new("dynamic_append","Sharpest.StringBench.AppendKernels.DynamicAppend")],optimize);
        Assert.Equal(1748,StringAppendProbe.Run(build.LibraryPath,optimize ? "SharpestO2" : "SharpestO0").Outputs.Count);
    }
    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Borrowed_parameters_without_owner_slots_still_emit_append_runtime(bool optimize)
    {
        var c=FrontendTests.Compile("static class Program { static void Append(ref string a,in string b) { a+=b; } static int Main()=>0; }");
        Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        Assert.All(c.Lir!.Functions,f=>Assert.DoesNotContain(f.Slots,s=>s.OwnsValue));
        var ir=c.EmitLlvm();
        Assert.Contains("@HeapReAlloc",ir);
        Assert.Contains("define internal void @sharpest_append_string",ir);
        using var directory=new TestDirectory();
        NativeLlvm.EmitObject(ir,Path.Combine(directory.Path,"append.obj"),optimize,c.Lir.LayoutTypes);
    }
    [WindowsTheory]
    [InlineData(false,"alloc")]
    [InlineData(true,"alloc")]
    [InlineData(false,"resize")]
    [InlineData(true,"resize")]
    [InlineData(false,"overflow")]
    [InlineData(true,"overflow")]
    public async Task Append_failure_and_length_overflow_terminate_before_unsafe_copy(bool optimize,string failure)
    {
        var body=failure=="resize" ? "string s=Dynamic(); s+=\"B\"; return Read(s);"
            : "string s=\"A\"; s+=\"B\"; return Read(s);";
        var c=FrontendTests.Compile(StringAppendCases.Source(body));
        Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        var ir=c.EmitLlvm();
        var helper=failure=="resize" ? "sharpest_realloc" : "sharpest_alloc_uninit";
        var start=ir.IndexOf("ptr @"+helper+"(",StringComparison.Ordinal);
        start=ir.LastIndexOf("define internal",start,StringComparison.Ordinal);
        var end=ir.IndexOf("}",start,StringComparison.Ordinal)+1;
        var block=ir[start..end];
        string call=failure=="resize" ? "%resized = call ptr @HeapReAlloc(ptr %heap, i32 0, ptr %object, i64 %size)"
            : "%object = call ptr @HeapAlloc(ptr %heap, i32 0, i64 %size)";
        Assert.Contains(call,block);
        block=block.Replace(call,failure=="resize" ? "%resized = inttoptr i64 0 to ptr" : "%object = inttoptr i64 0 to ptr");
        block=block.Replace("allockind(\"alloc,uninitialized\") \"alloc-family\"=\"sharpest_alloc\"","")
            .Replace("allockind(\"realloc,uninitialized\") \"alloc-family\"=\"sharpest_alloc\"","").Replace("ptr allocptr %object","ptr %object");
        if(failure=="overflow") block=block.Replace("@ExitProcess(i32 70)","@ExitProcess(i32 71)");
        ir=ir[..start]+block+ir[end..];
        if(failure=="overflow")
        {
            Assert.Contains("i32 1, i32 0 }",ir);
            ir=ir.Replace("i32 1, i32 0 }","i32 2147483647, i32 0 }");
        }
        using var directory=new TestDirectory();
        var obj=Path.Combine(directory.Path,"panic.obj");
        var exe=Path.Combine(directory.Path,"panic.exe");
        NativeLlvm.EmitObject(ir,obj,optimize,c.Lir!.LayoutTypes);
        var tc=NativeToolchain.Discover();
        var link=await ProcessRunner.RunAsync(tc.LinkerPath,
            ["/nologo","/machine:x64","/subsystem:console","/entry:sharpest_entry","/nodefaultlib",$"/out:{exe}",obj,
             tc.Kernel32Path,tc.RuntimeLibraryPath!,Path.Combine(Path.GetDirectoryName(tc.RuntimeLibraryPath)!,"libvcruntime.lib")]);
        Assert.Equal(0,link.ExitCode);
        Assert.Equal(70,(await ProcessRunner.RunAsync(exe,[])).ExitCode);
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Shared_static_address_with_longer_suffix_keeps_the_original_source(bool optimize)
    {
        var c=FrontendTests.Compile("static class Program { static int Main() { string s=\"A\"; s+=\"AB\"; var b=s.AsBytes(); return b[0]+b[1]+b[2]; } }");
        Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        var ir=c.EmitLlvm();
        const string prefix="{ ptr @sharpest_text0, i32 1, i32 0 }";
        Assert.Contains(prefix,ir);
        // Force legal static prefix sharing, with zeroed fresh storage so a
        // mistaken self-source retarget deterministically reads the wrong byte.
        ir=ir.Replace(prefix,"{ ptr @sharpest_text1, i32 1, i32 0 }")
            .Replace("@HeapAlloc(ptr %heap, i32 0, i64 %size)","@HeapAlloc(ptr %heap, i32 8, i64 %size)");
        using var directory=new TestDirectory();
        var obj=Path.Combine(directory.Path,"static.obj");
        var exe=Path.Combine(directory.Path,"static.exe");
        NativeLlvm.EmitObject(ir,obj,optimize,c.Lir!.LayoutTypes);
        var tc=NativeToolchain.Discover();
        var link=await ProcessRunner.RunAsync(tc.LinkerPath,
            ["/nologo","/machine:x64","/subsystem:console","/entry:sharpest_entry","/nodefaultlib",$"/out:{exe}",obj,
             tc.Kernel32Path,tc.RuntimeLibraryPath!,Path.Combine(Path.GetDirectoryName(tc.RuntimeLibraryPath)!,"libvcruntime.lib")]);
        Assert.Equal(0,link.ExitCode);
        Assert.Equal(196,(await ProcessRunner.RunAsync(exe,[])).ExitCode);
    }

}

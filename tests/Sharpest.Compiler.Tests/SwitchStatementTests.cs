using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class SwitchStatementTests
{
    [Theory]
    [MemberData(nameof(SwitchStatementCases.All), MemberType = typeof(SwitchStatementCases))]
    public void Statements_match_csharp(string name, string source, int expected, int allocations)
    {
        _ = name;
        _ = allocations;
        Assert.Equal(expected, CSharpDifferentialTests.ExecuteCSharp(source, VariantCases.CSharpAdapter));
    }

    [Theory]
    [MemberData(nameof(SwitchStatementCases.All), MemberType = typeof(SwitchStatementCases))]
    public void Statements_preserve_values_and_drop_every_owner(string name, string source, int expected, int allocations)
    {
        _ = name;
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(expected, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
    }

    [WindowsTheory]
    [MemberData(nameof(SwitchStatementCases.Native), MemberType = typeof(SwitchStatementCases))]
    public async Task Native_statements_match_reference(string name, string source, int expected, int allocations, bool optimize)
    {
        _ = allocations;
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name+".exe"), optimize);
        Assert.Equal(expected, (await ProcessRunner.RunAsync(build.ExecutablePath, [])).ExitCode);
    }

    [Theory]
    [InlineData("switch(1) { case 1: } return 0;", "", "SHP3026")]
    [InlineData("switch(1) { case 1: int x=1; break; } return 0;", "", "SHP3025")]
    [InlineData("switch(1) { case 1: break; case 1+0: break; } return 0;", "", "SHP3025")]
    [InlineData("switch(1) { default: break; default: break; } return 0;", "", "SHP3025")]
    [InlineData("switch((byte)1) { case 1: break; case (byte)1: break; } return 0;", "", "SHP3025")]
    [InlineData("switch(1) { case true: break; } return 0;", "", "SHP3020")]
    [InlineData("switch(true) { case 1: break; } return 0;", "", "SHP3020")]
    [InlineData("switch((byte)1) { case 256: break; } return 0;", "", "SHP3020")]
    [InlineData("switch((char)1) { case -1: break; } return 0;", "", "SHP3020")]
    [InlineData("int label=1; switch(1) { case label: break; } return 0;", "", "SHP3020")]
    [InlineData("switch(1) { case 2147483647+1: break; } return 0;", "", "SHP3020")]
    [InlineData("switch(1) { case 1/0: break; } return 0;", "", "SHP3020")]
    [InlineData("switch(1) { case >0: break; } return 0;", "", "SHP3025")]
    [InlineData("switch(1) { case 1 when true: break; } return 0;", "", "SHP3025")]
    [InlineData("switch(1) { case var x: break; } return 0;", "", "SHP3025")]
    [InlineData("switch(1) { case 1: goto case 2; case 2: break; } return 0;", "", "SHP0002")]
    [InlineData("switch(1) { default: continue; } return 0;", "", "SHP1005")]
    [InlineData("switch(1) { case 1: if(Test()) break; } return 0;", "", "SHP3026")]
    [InlineData("switch(1) { case 1: while(Test()) { break; } } return 0;", "", "SHP3026")]
    [InlineData("switch(1) { default: switch(1) { default: break; } } return 0;", "", "SHP3026")]
    [InlineData("switch(New(1)) { default: return 0; }", "", "SHP3020")]
    [InlineData("int x; switch(Test()?1:2) { case 1: x=1; break; } return x;", "", "SHP2001")]
    [InlineData("int x; switch(Test()) { case true: x=1; break; case false: break; } return x;", "", "SHP2001")]
    [InlineData("switch(Test()) { case true: return 1; }", "", "SHP2002")]
    [InlineData("switch(1) { case 1: { int local=1; break; } } return local;", "", "SHP1002")]
    [InlineData("switch(1) { case 1: { int x=1; break; } } int x=2; return x;", "", "SHP1003")]
    [InlineData("Leaf x=New(1); switch(Test()) { case true: Take(x); break; default: break; } return x.Value;", "static int Take(Leaf value)=>value.Value;", "OWN2001")]
    [InlineData("Leaf x=New(1); ref Leaf alias=ref x; switch(1) { default: Take(x); break; } return alias.Value;", "static int Take(Leaf value)=>value.Value;", "OWN2001")]
    [InlineData("return Bad(1).Value;", "static ref Leaf Bad(int n) { switch(n) { default: { Leaf x=New(1); return ref x; } } }", "SHP3010")]
    public void Unsupported_or_unsafe_statements_are_diagnosed(string body, string helpers, string code)
    {
        var compilation = FrontendTests.Compile(VariantCases.Source(body, "static bool Test()=>true;"+helpers));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == code);
    }

    [WindowsTheory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task Only_the_selected_section_can_panic(bool selected, bool optimize)
    {
        var source = VariantCases.Source("int zero=0; switch("+(selected?"true":"false")+
            ") { case true: return 1/zero; default: return 7; }");
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        if (selected) Assert.Throws<SharpestPanicException>(() => compilation.Interpret());
        else Assert.Equal(7, compilation.Interpret());
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path,"panic.exe"), optimize);
        Assert.Equal(selected?70:7, (await ProcessRunner.RunAsync(build.ExecutablePath, [])).ExitCode);
    }
}

public static class SwitchStatementCases
{
    public static IEnumerable<object[]> All()
    {
        yield return Case("once", "int n=1; switch(Next(ref n)) { case 1: n+=3; break; default: n=99; break; } return n;", 5);
        yield return Case("snapshot", "int n=1; switch(n++) { default: return 99; case 1: return n; case 2: return 98; }", 2);
        yield return Case("empty", "int n=1; switch(Next(ref n)) {} return n;", 2);
        yield return Case("no_match", "int n=1; switch(n) { case 2: return 99; } return 7;", 7);
        yield return Case("grouped", "switch(3) { case 1: case 2: case 3: return 7; default: return 9; }", 7);
        yield return Case("default_first", "switch(2) { default: return 9; case 2: return 7; }", 7);
        yield return Case("default_middle", "switch(3) { case 1: return 9; default: return 8; case 3: return 7; }", 7);
        yield return Case("default_fallback", "switch(9) { case 1: return 9; default: return 7; case 3: return 8; }", 7);
        yield return Case("default_grouped", "switch(9) { default: case 1: return 7; case 3: return 8; }", 7);
        yield return Case("bool_exhaustive", "int n; switch(Test()) { case true: n=7; break; case false: n=9; break; } return n;", 7);
        yield return Case("bool_returns", "switch(Test()) { case false: return 9; case true: return 7; }", 7);
        yield return Case("int_extrema", "switch(-2147483648) { case int.MinValue: return 7; case int.MaxValue: return 9; default: return 0; }", 7);
        yield return Case("constants", "switch(7) { case 1+2*3: return 7; case unchecked(2147483647+1): return 9; default: return 0; }", 7);
        yield return Case("byte_exhaustive", "byte value=17; int result; switch(value) { "+string.Concat(Enumerable.Range(0,256).Select(i=>"case "+i+":"))+"result=7; break; } return result;",7);
        yield return Case("byte", "byte b=255; switch(b) { case 0: return 9; case byte.MaxValue: return 7; default: return 0; }", 7);
        yield return Case("char", "char c=(char)65535; switch(c) { case char.MaxValue: return 7; case (char)0: return 9; default: return 0; }", 7);
        yield return Case("char_promote", "switch(59) { case ';': return 7; default: return 0; }", 7);
        yield return Case("break_switch", "int n=0; for(int i=0;i<3;i++) { switch(i) { case 1: n+=4; break; default: n++; break; } n++; } return n;", 9);
        yield return Case("continue_for", "int n=0; for(int i=0;i<4;i++) { switch(i) { case 1: case 2: continue; default: n+=i; break; } n++; } return n;", 5);
        yield return Case("continue_while", "int n=0; int i=0; while(i<4) { i++; switch(i) { case 2: continue; default: n+=i; break; } n++; } return n;", 11);
        yield return Case("nested_switch", "int n=0; for(int i=0;i<3;i++) { switch(i) { case 0: switch(i) { default: continue; } default: n++; break; } n+=2; } return n;", 6);
        yield return Case("loop_in_switch", "int n=0; switch(1) { case 1: for(int i=0;i<3;i++) { if(i==1) continue; n++; if(i==2) break; } n+=5; break; } return n;", 7);
        yield return Case("if_exit", "switch(1) { default: if(Test()) return 7; else return 9; }", 7);
        yield return Case("infinite_exit", "switch(1) { default: while(true) { return 7; } }", 7);
        yield return Case("nested_returns", "switch(1) { default: switch(2) { default: return 7; } }", 7);
        yield return Case("local_scope", "int n=0; switch(1) { case 1: { int x=7; n=x; break; } default: { int x=9; n=x; break; } } return n;", 7);
        yield return Case("selector_temporary", "switch(New(7).Value) { case 7: return 7; default: return 0; }", 7, 1);
        yield return Case("owned_break", "switch(1) { default: { Leaf x=New(7); break; } } return 7;", 7, 1);
        yield return Case("owned_return", "switch(1) { default: { Leaf x=New(7); return x.Value; } }", 7, 1);
        yield return Case("owned_continue", "int n=0; for(int i=0;i<3;i++) { Leaf outer=New(i); switch(i) { default: { Leaf inner=New(i); n+=inner.Value; continue; } } } return n;", 3, 6);
        yield return Case("owned_reentry", "int n=0; for(int i=0;i<3;i++) { switch(i) { default: { Leaf x=New(i+1); n+=x.Value; break; } } } return n;", 6, 3);
        yield return Case("move_restore", "Leaf x=New(1); switch(Test()) { case true: Take(x); x=New(7); break; default: Take(x); x=New(9); break; } return x.Value;", 7, 2);
        yield return Case("ref_return", "Leaf x=New(7); return Select(in x,1).Value;", 7, 1);
        yield return Case("view_return", "int[] x={7,9}; var span=View(x,1); return span[0];", 7, 1);
        yield return Case("foreach_continue", "int[] x={1,2,3}; int n=0; foreach(var item in x) { switch(item) { case 2: continue; default: n+=item; break; } n++; } return n;", 6, 1);
        yield return Case("owned_foreach", "List<Leaf> x=new(3); x.Add(New(1)); x.Add(New(2)); x.Add(New(3)); int n=0; foreach(var item in x.IntoIter()) { switch(item.Value) { case 2: continue; default: n+=item.Value; break; } } return n;", 4, 4);
        yield return Case("array_cleanup", "switch(1) { default: { Leaf[] x={New(1),New(2)}; return x[0].Value+x[1].Value; } }", 3, 3);
        yield return Case("out_assignment", "int n; switch(Test()) { case true: Set(out n,7); break; default: n=9; break; } return n;", 7);
        yield return Case("switch_expression", "switch(2 switch { 2=>1, _=>0 }) { case 1: return 7; default: return 9; }", 7);
    }

    private static object[] Case(string name, string body, int expected, int allocations=0) => [name, Source(body), expected, allocations];

    public static IEnumerable<(string Source,string[] Events)> ResourceTraces()
    {
        yield return (Source("switch(New(7).Value) { default: { Leaf x=New(9); break; } } return 0;"),["a1:4","d1","a2:4","d2"]);
        yield return (Source("switch(New(7).Value) {} return 0;"),["a1:4","d1"]);
        yield return (Source("Leaf outer=New(1); switch(1) { default: { Leaf inner=New(2); return inner.Value; } }"),["a1:4","a2:4","d2","d1"]);
        yield return (Source("for(int i=0;i<2;i++) { Leaf outer=New(i); switch(i) { default: { Leaf inner=New(i); continue; } } } return 0;"),["a1:4","a2:4","d2","d1","a3:4","a4:4","d4","d3"]);
        yield return (Source("switch(1) { default: { Leaf outer=New(1); for(int i=0;i<3;i++) { Leaf inner=New(i); break; } break; } } return 0;"),["a1:4","a2:4","d2","d1"]);
        yield return (Source("Leaf x=New(1); switch(true) { case true: { Leaf y=x; break; } default: break; } return 0;"),["a1:4","d1"]);
        yield return (Source("switch(Test()) { case false: { Leaf x=New(1); return x.Value; } default: return 7; }"),[]);
        yield return (Source("switch(1) { default: { Leaf[] x={New(1),New(2)}; return x[0].Value; } }"),["a1:16","a2:4","a3:4","d2","d3","d1"]);
    }

    public static string Source(string body) => VariantCases.Source(body, """
        static int Next(ref int n) { int old=n; n++; return old; }
        static bool Test()=>true;
        static int Take(Leaf x)=>x.Value;
        static void Set(out int value,int number) { value=number; }
        static ref readonly Leaf Select(in Leaf x,int n) { switch(n) { case 1: return ref x; default: return ref x; } }
        static ReadOnlySpan<int> View(ReadOnlySpan<int> x,int n) { switch(n) { case 1: return x.Slice(0,1); default: return x; } }
        """);

    public static IEnumerable<object[]> Native() => All().SelectMany(c => new[] { c.Concat(new object[] { false }).ToArray(), c.Concat(new object[] { true }).ToArray() });
}

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class EnumTests
{
    [Theory]
    [MemberData(nameof(EnumCases.All), MemberType = typeof(EnumCases))]
    public void Values_match_csharp(string name, string source, int expected, int allocations)
    {
        _ = name;
        _ = allocations;
        Assert.Equal(expected, CSharpDifferentialTests.ExecuteCSharp(source, VariantPatternCases.Adapter));
    }

    [Theory]
    [MemberData(nameof(EnumCases.All), MemberType = typeof(EnumCases))]
    public void Interpreter_preserves_values_and_resources(string name, string source, int expected, int allocations)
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
    [MemberData(nameof(EnumCases.Native), MemberType = typeof(EnumCases))]
    public async Task Native_values_match_reference(string name, string source, int expected, int allocations, bool optimize)
    {
        _ = allocations;
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name+".exe"), optimize);
        Assert.Equal(expected, (await ProcessRunner.RunAsync(build.ExecutablePath, [])).ExitCode);
    }

    [Theory]
    [MemberData(nameof(EnumCases.Invalid), MemberType = typeof(EnumCases))]
    public void Invalid_csharp_enum_programs_are_also_rejected(string source)
    {
        var reference = CSharpCompilation.Create("InvalidEnum", [CSharpSyntaxTree.ParseText(source)],
            [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        Assert.Contains(reference.GetDiagnostics(), d => d.Severity == DiagnosticSeverity.Error);
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("enum E : long { A }", "SHP3027")]
    [InlineData("enum E : char { A }", "SHP3027")]
    [InlineData("[System.Flags] enum E { A=1 }", "SHP0002")]
    [InlineData("enum E { [System.Obsolete] A }", "SHP0002")]
    public void Unsupported_declarations_are_explicit(string declaration, string code)
    {
        var compilation = FrontendTests.Compile(declaration+" static class Program { static int Main()=>0; }");
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == code);
    }

    [Fact]
    public void Layout_preserves_the_full_underlying_domain()
    {
        var compilation = FrontendTests.Compile(EnumCases.Source("var a=Option<E>.Some((E)99); var b=Option<B>.Some((B)255); return (int)a.Unwrap()+(int)b.Unwrap();"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var record = compilation.Hir!.Types.Single(t => t.Name == "Record");
        var e = Assert.IsType<EnumTypeSymbol>(record.Fields[1].Type);
        var b = Assert.IsType<EnumTypeSymbol>(record.Fields[0].Type);
        Assert.Equal(4, TargetLayout.Get(e).Size);
        Assert.Equal(4, TargetLayout.Get(e).Alignment);
        Assert.Equal(1, TargetLayout.Get(b).Size);
        Assert.Null(TargetLayout.Get(e).Niche);
        Assert.Null(TargetLayout.Get(b).Niche);
        Assert.Equal(new[] {0,4,8}, TargetLayout.Get(record).Fields.Select(f => f.Offset));
        Assert.Equal(12, TargetLayout.Get(record).Size);
        var variants = compilation.Lir!.LayoutTypes.OfType<VariantTypeSymbol>().ToArray();
        Assert.Equal(8, TargetLayout.Get(variants.Single(t => t.ValueType == e)).Size);
        Assert.Equal(2, TargetLayout.Get(variants.Single(t => t.ValueType == b)).Size);
        Assert.All(variants, v => Assert.Null(TargetLayout.GetVariant(v).Niche));
    }

    [Fact]
    public void Excessive_forward_dependencies_are_diagnosed()
    {
        var members=string.Join(",", Enumerable.Range(0,258).Select(i=>"V"+i+(i==257 ? "=0" : "=V"+(i+1))));
        var compilation=FrontendTests.Compile(EnumCases.Source("return 0;",declarations:"enum Deep { "+members+" }"));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,d=>d.Code=="SHP3027" && d.Message.Contains("256"));
    }

    [Theory]
    [InlineData("E", "E.A=>1,E.C=>2", "SHP3021")]
    [InlineData("B", "B.Zero=>1,B.One=>2,B.Max=>3", "SHP3021")]
    [InlineData("E", "E.A=>1,E.Alias=>2,_=>3", "SHP3022")]
    [InlineData("E", ">Other.A=>1,_=>0", "SHP3020")]
    public void Enum_patterns_cover_underlying_values_and_reject_alias_overlap(string type, string arms, string code)
    {
        var compilation = FrontendTests.Compile(EnumCases.Source(type+" value=default; return value switch { "+arms+" };"));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == code);
    }
}

public static class EnumCases
{
    public static string Source(string body, string members = "", string declarations = "") => """
        using System;
        using System.Collections.Generic;
        using Sharpest;
        enum E { Zero, A=3, Alias=A, C, Negative=-7, High=int.MaxValue, Low=int.MinValue }
        enum B : byte { Zero, One, Max=255 }
        enum Other { Zero, A=3 }
        enum Empty { }
        struct Record { public B First; public E Value; public B Last; }
        class Holder { public E Value; }
        static class Program
        {
            private enum Local { Start, End=7 }
            static E Echo(E value)=>value;
            static B EchoByte(B value)=>value;
            static E Read(in E value)=>value;
            static void Write(out E value) { value=E.C; }
            static ref E At(ref E value,ref int count) { count++; return ref value; }
            static E Next(ref E value) { E old=value; value++; return old; }
            static int Index(ref int value) { value++; return 0; }
        """+members+" static int Main() { "+body+" } } "+declarations;

    public static IEnumerable<object[]> All()
    {
        yield return Case("named", "E value=E.C; return (int)value;",4);
        yield return Case("defaults", "E a=default; B b=default(B); Empty c=new Empty(); return (int)a+(int)b+(int)c;",0);
        yield return Case("unnamed", "E a=(E)19; B b=(B)254; return (int)a+(int)b-250;",23);
        yield return Case("zero", "E a=1-1; return Echo(0)==a ? 7:0;",7);
        yield return Case("zero_byte", "E a=(byte)0; return a==0 ? 7:0;",7);
        yield return Case("zero_byte_compare", "E a=(byte)0; return a==(byte)0 ? 7:0;",7);
        yield return Case("integer_promotion", "E a=E.A; byte b=2; char c=(char)1; a+=b; return (int)(a+c)+(int)(b+a);",13);
        yield return Case("byte_zero_pattern", "E a=default; return a switch { (byte)0=>7,_=>0 };",7);
        yield return Case("aliases", "return E.A==E.Alias && E.A!=E.C ? 7:0;",7);
        yield return Case("nested", "Local state=Local.End; return (int)state;",7);
        yield return Case("empty", "Empty value=(Empty)7; return (int)value;",7);
        yield return Case("arithmetic", "E a=E.A; E b=a+2; E c=2+a; return (int)b+(int)c+(int)(b-1)+(c-a);",16);
        yield return Case("byte_arithmetic", "B a=B.One; byte n=2; B b=a+n; B c=n+a; byte d=b-a; return (int)b+(int)c+d;",8);
        yield return Case("byte_literals", "B a=B.One; return (int)(a+(1+2))+(int)((1+2)+a)+(int)(a-1);",8);
        yield return Case("byte_wrap", "B a=B.Max; byte n=1; B b=a+n; B c=B.Zero; byte d=c-a; return (int)b+d;",1);
        yield return Case("complement", "E a=E.A; B b=B.One; return ((int)~a & 255)+(int)~b-250;",256);
        yield return Case("bitwise", "E a=(E)5; E b=E.A; return (int)(a&b)+(int)(a|b)+(int)(a^b);",14);
        yield return Case("compare", "E a=E.Negative; E b=E.A; return a<b && a<=b && b>a && b>=a && a!=b && a==a ? 7:0;",7);
        yield return Case("byte_compare", "B a=B.Max; B b=B.One; return a>b && b<a ? 7:0;",7);
        yield return Case("compare_zero", "E a=default; return a==0 && 0==a && a>=0 && 0<=a ? 7:0;",7);
        yield return Case("constant_fold", "return (int)(E.A+2)+(int)(B.One+2);",8);
        yield return Case("constant_wrap", "return (int)unchecked(B.Max+1)+(int)unchecked(B.Zero-B.Max);",1);
        yield return Case("constant_conditional", "return (int)(true ? E.C:E.A);",4);
        yield return Case("conditional_zero_left", "bool f=false; var value=f ? 0:E.C; return (int)value;",4);
        yield return Case("conditional_zero_right", "bool f=true; var value=f ? E.C:0; return (int)value;",4);
        yield return Case("conditional_target", "bool f=true; E value=f ? 0:E.C; return (int)value;",0);
        yield return Case("int_wrap", "E value=E.High; value++; return value==E.Low ? 7:0;",7);
        yield return Case("increment", "B value=B.Max; B old=value++; B current=++value; --value; value--; return (int)old+(int)current+(int)value-250;",261);
        yield return Case("compound_byte", "B value=B.Max; value+=1; value-=1; value&=(B)15; value|=(B)16; value^=(B)1; return (int)value;",30);
        yield return Case("compound_enum_difference", "B value=B.One; value-=B.Max; return (int)value;",2);
        yield return Case("compound_int", "E value=E.A; value+=2; value-=1; value|=(E)8; value&=(E)15; value^=E.A; return (int)value;",15);
        yield return Case("compound_index_once", "E[] a={E.A}; int n=0; a[Index(ref n)]+=2; return (int)a[0]+n*10;",15,1);
        yield return Case("compound_ref_once", "E[] a={E.A}; int n=0; At(ref a[0],ref n)|=(E)8; return (int)a[0]+n*10;",21,1);
        yield return Case("increment_index_once", "E[] a={E.A}; int n=0; E old=a[Index(ref n)]++; return (int)old+(int)a[0]+n*10;",17,1);
        yield return Case("in_out_ref", "E value; Write(out value); E read=Read(in value); ref E alias=ref value; alias++; return (int)read+(int)value;",9);
        yield return Case("cast_other", "E value=E.A; Other other=(Other)value; return (int)other;",3);
        yield return Case("cast_byte", "E value=(E)257; B other=(B)value; return (int)other;",1);
        yield return Case("cast_char", "E value=(E)65537; char c=(char)value; return c;",1);
        yield return Case("cast_char_input", "char c=(char)259; B value=(B)c; return (int)value;",3);
        yield return Case("unchecked_constant", "B value=unchecked((B)(-1)); return (int)value;",255);
        yield return Case("fields", "Record r=new() { First=B.One,Value=E.C,Last=B.Max }; r.Value++; return (int)r.First+(int)r.Value+(int)r.Last-250;",11);
        yield return Case("class_field", "Holder h=new() { Value=E.C }; h.Value++; return (int)h.Value;",5,1);
        yield return Case("array_defaults", "B[] values=new B[2]; values[1]=B.Max; return (int)values[0]+(int)values[1];",255,1);
        yield return Case("foreach", "E[] values={E.A,E.C}; int n=0; foreach(var item in values) n+=(int)item; return n;",7,1);
        yield return Case("span", "B[] values={B.One,B.Max}; Span<B> span=values; span[1]++; return (int)span[0]+(int)span[1];",1,1);
        yield return Case("list", "List<E> values=new(2); values.Add(E.A); values.Add(E.C); int n=0; foreach(var item in values) n+=(int)item; return n;",7,1);
        yield return Case("option", "var value=Option<E>.Some((E)99); return value switch { {IsSome:true,Value:E.A}=>0, {IsSome:true,Value:var item}=>(int)item, {IsNone:true}=>1 };",99);
        yield return Case("option_byte", "var value=Option<B>.Some(B.Max); return value switch { {IsSome:true,Value:B.Max}=>7, _=>0 };",7);
        yield return Case("option_byte_mismatch", "var value=Option<B>.Some((B)254); return value switch { {IsSome:true,Value:B.Max}=>0, {IsSome:true,Value:var item}=>(int)item, _=>1 };",254);
        yield return Case("option_guard", "var value=Option<E>.Some(E.C); return value switch { {IsSome:true,Value:var item} when item==E.A=>0, {IsSome:true,Value:var item}=>(int)item, _=>1 };",4);
        yield return Case("result", "var value=Result<E,B>.Err(B.Max); return value switch { {IsErr:true,Error:B.Max}=>7, _=>0 };",7);
        yield return Case("result_mismatch", "var value=Result<E,B>.Err((B)254); return value switch { {IsErr:true,Error:B.Max}=>0, {IsErr:true,Error:var item}=>(int)item, _=>1 };",254);
        yield return Case("switch", "E value=E.C; switch(value) { case E.A: return 1; case E.C: return 7; default: return 0; }",7);
        yield return Case("switch_once", "E value=E.A; switch(Next(ref value)) { case E.A: return (int)value; default: return 0; }",4);
        yield return Case("switch_unnamed", "E value=(E)99; return value switch { E.A=>0, E.C=>1, _=>7 };",7);
        yield return Case("switch_zero", "E value=default; switch(value) { case 0: return 7; default: return 0; }",7);
        yield return Case("switch_byte", "B value=(B)254; return value switch { B.Max=>0, (B)254=>7, _=>1 };",7);
        yield return Case("switch_constant_expression", "E value=E.C; switch(value) { case E.A+1: return 7; default: return 0; }",7);
        yield return Case("switch_constant_zero", "E value=default; switch(value) { case true?0:E.A: return 7; default: return 0; }",7);
        yield return Case("forward", "return (int)Forward.A+(int)Forward.B+(int)Forward.C;",12,0,"", "enum Forward { A=C+1,B=A+1,C=3 }");
        yield return Case("initializer_unchecked", "return (int)Tiny.A+(int)Tiny.B;",255,0,"", "enum Tiny : byte { A=unchecked((byte)-1),B=0 }");
        yield return Case("initializer_chars", "return (int)Letters.A+(int)Letters.B;",131,0,"", "enum Letters { A='A',B }");
        yield return Case("namespace_import", "return (int)State.End;",7,0,"", "namespace States { enum State { End=7 } }");
        yield return Case("global_shadow", "int E=9; return (int)global::E.C+E;",13);
        yield return Case("global_label_shadow", "int E=9; global::E value=global::E.C; switch(value) { case global::E.C: return E; default: return 0; }",9);
        yield return Case("public_nested", "return (int)Public.State.End;",7,0,"","class Public { public enum State { End=7 } }");
        yield return Case("local_member_shadow", "Record E=new() { Value=global::E.C }; return (int)E.Value;",4);
    }

    public static IEnumerable<object[]> Invalid()
    {
        foreach (var body in new[] {
            "E value=1; return 0;", "int n=0; E value=n; return 0;", "E a=E.A; Other b=a; return 0;", "E a=(char)0; return 0;",
            "E value=E.A; return value;", "E a=E.A; Other b=Other.A; return a==b ? 1:0;",
            "E value=E.A; return (int)(value*2);", "E value=E.A; return (int)(value<<1);",
            "E value=E.A; return (int)+value;", "E value=E.A; return (int)-value;",
            "E value=E.A; value+=E.C; return 0;", "B value=B.One; int n=1; value+=n; return 0;",
            "B value=(B)256; return 0;", "B value=(B)(-1); return 0;", "bool value=(bool)E.A; return 0;",
            "B value=B.Max+1; return 0;", "E value=E.High+1; return 0;", "byte value=B.Zero-B.Max; return 0;",
            "E value=E.A; switch(value) { case E.A: break; case E.Alias: break; } return 0;",
            "E value=E.A; switch(value) { case 1: break; } return 0;",
            "E value=E.A; ref int alias=ref value; return alias;",
            "E value=E.A; return value switch { >Other.A=>1,_=>0 };",
            "int E=1; return (int)E.A;", "return (int)E.Unknown;",
            "return (int)Private.State.A;", "return (int)((Private.State)1);",
            "E value=E.A; switch(value) { case (Private.State)1: return 1; default: return 0; }"
        }) yield return [Source(body, declarations:"class Private { enum State { A } }")];
        foreach (var declaration in new[] {
            "enum Bad { A=A }", "enum Bad { A=B,B=A }", "enum Bad { A=int.MaxValue,B }",
            "enum Bad:byte { A=255,B }", "enum Bad:byte { A=-1 }", "enum Bad:byte { A=256 }",
            "enum Bad { A=(Bad)1 }", "enum Bad { A=Other.A }", "enum Bad { A=1/0 }",
            "enum Bad { A=2147483647+1 }", "enum Bad { A,A }", "enum Bad { Bad }"
        }) yield return [Source("return 0;",declarations:declaration)];
    }

    private static object[] Case(string name, string body, int expected, int allocations=0, string members="", string declarations="") =>
        [name, (name=="namespace_import" ? "using States;\n" : "")+Source(body,members,declarations),expected,allocations];
    public static IEnumerable<object[]> Native() => All().SelectMany(c => new[] { c.Concat(new object[] {false}).ToArray(),c.Concat(new object[] {true}).ToArray() });
}

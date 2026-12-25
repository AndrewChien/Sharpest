using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class RecordStructTests
{
    [Theory]
    [MemberData(nameof(RecordStructCases.All), MemberType=typeof(RecordStructCases))]
    public void Records_match_csharp(string name,string source,int expected,int allocations)
    {
        _=name;
        _=allocations;
        Assert.Equal(expected,CSharpDifferentialTests.ExecuteCSharp(source,VariantCases.CSharpAdapter));
    }

    [Theory]
    [MemberData(nameof(RecordStructCases.All), MemberType=typeof(RecordStructCases))]
    public void Interpreter_preserves_values_and_resource_counts(string name,string source,int expected,int allocations)
    {
        _=name;
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var result=compilation.InterpretWithResources();
        Assert.Equal(expected,result.ExitCode);
        Assert.Equal(allocations,result.AllocationCount);
        Assert.Equal(allocations,result.DropCount);
    }

    [WindowsTheory]
    [MemberData(nameof(RecordStructCases.Native), MemberType=typeof(RecordStructCases))]
    public async Task Native_records_match_reference(string name,string source,int expected,int allocations,bool optimize)
    {
        _=allocations;
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,name+".exe"),optimize);
        Assert.Equal(expected,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }

    [Theory]
    [MemberData(nameof(RecordStructCases.Invalid), MemberType=typeof(RecordStructCases))]
    public void Invalid_record_operations_are_rejected_by_both_languages(string source)
    {
        var reference=CSharpCompilation.Create("InvalidRecord",[CSharpSyntaxTree.ParseText(source)],
            [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        Assert.Contains(reference.GetDiagnostics(),d=>d.Severity==DiagnosticSeverity.Error);
        var compilation=FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Throws<InvalidOperationException>(()=>compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("record struct R(int X);","SHP3028")]
    [InlineData("record R(int X);","SHP3028")]
    [InlineData("readonly record struct R(string Text);","SHP3028")]
    [InlineData("readonly record struct R(Leaf Value);","SHP3028")]
    [InlineData("readonly record struct R(int[] Values);","SHP3028")]
    [InlineData("readonly record struct R(Span<int> View);","SHP3013")]
    [InlineData("readonly record struct R(int X=7);","SHP0002")]
    [InlineData("readonly record struct R<T>(T Value);","SHP0002")]
    [InlineData("readonly record struct R { public int X; }","SHP0002")]
    [InlineData("readonly record struct R(int X) { public bool Equals(R other)=>true; }","SHP1003")]
    [InlineData("readonly record struct R(R Value);","SHP3002")]
    public void Record_boundaries_are_explicit(string declaration,string code)
    {
        var compilation=FrontendTests.Compile(RecordStructCases.Source("return 0;",declarations:declaration));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,d=>d.Code==code);
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Native_structural_hashes_only_read_active_payloads(bool optimize)
    {
        var body="var a=new VariantRecord(Option<int>.None,Result<int,bool>.Ok(7)); "+
            "var b=new VariantRecord(Option<int>.None,Result<int,bool>.Ok(7)); "+
            "var c=new VariantRecord(Option<int>.Some(3),Result<int,bool>.Err(true)); "+
            "var d=new PlainRecord(new Plain { X=7,Y=9 }); "+
            "var e=new PlainRecord(new Plain { X=7,Y=9 }); "+
            "return a==b && a.GetHashCode()==b.GetHashCode() && a.GetHashCode()==unchecked(-1521134295+7) && "+
            "c.GetHashCode()==unchecked((-1521134295+3)*-1521134295+(2*-1521134295+1)) && "+
            "d==e && d.GetHashCode()==e.GetHashCode()?7:0;";
        var compilation=FrontendTests.Compile(RecordStructCases.Source(body));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Equal(7,compilation.Interpret());
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,"hash.exe"),optimize);
        Assert.Equal(7,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }

    [Theory]
    [InlineData("return 0;","readonly record struct R(int X,int X); while")]
    [InlineData("return 0;","readonly record struct R(int X,int X);")]
    [InlineData("return 0;","readonly record struct R(int R);")]
    [InlineData("return 0;","readonly record struct R(int Equals);")]
    [InlineData("return 0;","readonly record struct R(Other Value); struct Other { public R Value; }")]
    [InlineData("VariantRecord r=new(); return 0;","")]
    [InlineData("VariantRecord r=default; return 0;","")]
    [InlineData("Point p=new(1,2); p.ToString(); return 0;","")]
    public void Unsupported_or_malformed_records_produce_diagnostics(string body,string declarations)
    {
        var compilation=FrontendTests.Compile(RecordStructCases.Source(body,declarations:declarations));
        Assert.False(compilation.Success);
        Assert.NotEmpty(compilation.Diagnostics);
        Assert.Throws<InvalidOperationException>(()=>compilation.EmitLlvm());
    }

    [Fact]
    public void Deconstruct_keeps_the_existing_exclusive_out_rule()
    {
        var source=RecordStructCases.Source("Point p=new(3,4); int x; p.Deconstruct(out x,out x); return x;");
        Assert.Equal(4,CSharpDifferentialTests.ExecuteCSharp(source,VariantCases.CSharpAdapter));
        var compilation=FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,d=>d.Code=="OWN2002");
    }

    [Fact]
    public void Layout_uses_inline_values_and_properties_have_no_ref_address()
    {
        var compilation=FrontendTests.Compile(RecordStructCases.Source("Point value=new(3,4); return value.Sum();"));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var point=compilation.Hir!.Types.Single(t=>t.Name=="Point");
        Assert.True(point.IsReadOnlyRecord && point.IsCopy && point.HasDefaultValue);
        Assert.All(point.Fields,f=>Assert.True(f.IsInitOnlyProperty && f.IsAccessibleOutsideType));
        Assert.Equal(8,TargetLayout.Get(point).Size);
        Assert.Equal(new[]{0,4},TargetLayout.Get(point).Fields.Select(f=>f.Offset));
        var mixed=compilation.Hir.Types.Single(t=>t.Name=="Mixed");
        Assert.Equal(12,TargetLayout.Get(mixed).Size);
        Assert.Equal(new[]{0,4,8,10},TargetLayout.Get(mixed).Fields.Select(f=>f.Offset));
        Assert.Equal(ParameterMode.In,compilation.Hir.Functions.Single(f=>f.Symbol.FullName=="Point.Sum").Symbol.Receiver!.Mode);
    }

    [Theory]
    [InlineData("var r=new VariantRecord(Option<int>.None,Result<int,bool>.Ok(7)); return r.GetHashCode()==r.GetHashCode()?7:0;")]
    [InlineData("var a=new PlainRecord(new Plain { X=7,Y=9 }); var b=new PlainRecord(new Plain { X=7,Y=9 }); return a==b && a.GetHashCode()==b.GetHashCode()?7:0;")]
    public void Structural_hashes_preserve_the_equality_contract(string body)
    {
        var compilation=FrontendTests.Compile(RecordStructCases.Source(body));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Equal(7,compilation.Interpret());
    }
}

public static class RecordStructCases
{
    public static string Source(string body,string helpers="",string declarations="") => """
        using System;
        using System.Collections.Generic;
        using Sharpest;
        enum Flag:byte { Zero,One,Max=255 }
        readonly record struct Point(int X,int Y) {
            public int Sum()=>X+this.Y;
            public Point Shift(int n)=>this with { X=X+n,Y=Y+n };
        }
        readonly record struct Mixed(byte Byte,int Number,char Character,bool Bit);
        readonly record struct Empty;
        readonly record struct Nested(Point Point,Flag Flag);
        struct Plain { public int X; public int Y; }
        readonly record struct PlainRecord(Plain Value);
        readonly record struct VariantRecord(Option<int> Item,Result<int,bool> Outcome);
        class Leaf { public int Value; }
        class Holder { public Point Value; }
        static class Program {
            static int Next(ref int n) { n++; return n; }
            static Point Echo(Point value)=>value;
            static int Read(in Point value)=>value.X+value.Y;
            static int ReadInt(in int value)=>value;
            static int Change(ref Point value) { value=new(9,10); return 7; }
            static void Write(out Point value) { value=new(3,4); }
            static ref Point Alias(ref Point value)=>ref value;
            static Point Make(ref int n) { n++; return new(3,4); }
        """+helpers+" static int Main() { "+body+" } } "+declarations;

    public static IEnumerable<object[]> All()
    {
        yield return Case("positional","Point p=new Point(3,4); return p.X+p.Y;",7);
        yield return Case("target_new","Point p=new(3,4); return p.Sum();",7);
        yield return Case("defaults","Point a=new(); Point b=default; Empty c=new(); return a==b && c==default(Empty)?7:0;",7);
        yield return Case("initializers","Point p=new(){X=3,Y=4}; return p.Sum();",7);
        yield return Case("partial_initializer","Point p=new(){Y=7}; return p.Sum();",7);
        yield return Case("constructor_then_init","Point p=new(1,2){X=7}; return p.X+p.Y;",9);
        yield return Case("named","Point p=new(Y:4,X:3); return p.Sum();",7);
        yield return Case("named_in_order","Point p=new(X:3,4); return p.Sum();",7);
        yield return Case("constructor_order","int n=0; Point p=new(Y:Next(ref n),X:Next(ref n)); return p.X*10+p.Y+n;",23);
        yield return Case("initializer_order","int n=0; Point p=new(Next(ref n),Next(ref n)){Y=Next(ref n),X=Next(ref n)}; return p.X*10+p.Y+n;",47);
        yield return Case("constructor_snapshot","Point p=new(1,2); Point copy=new(p.X,Change(ref p)); return copy.X*10+copy.Y+p.X;",26);
        yield return Case("value_copy","Point a=new(3,4); Point b=a; a=new(9,10); return b.Sum();",7);
        yield return Case("pass_return","Point p=Echo(new(3,4)); return Read(in p);",7);
        yield return Case("out_ref","Point p; Write(out p); ref Point alias=ref Alias(ref p); alias=new(4,5); return p.Sum();",9);
        yield return Case("readonly_method","Point p=new(3,4); return Read(p);",7);
        yield return Case("temporary_property","return new Point(3,4).X;",3);
        yield return Case("temporary_method","return new Point(3,4).Sum();",7);
        yield return Case("property_snapshot","Point p=new(3,4); return Add(p.X,Change(ref p));",10,0,"static int Add(int a,int b)=>a+b;");
        yield return Case("implicit_in_property","Point p=new(3,4); return ReadInt(p.X);",3);
        yield return Case("implicit_in_snapshot","Point p=new(3,4); return Observe(p.X,Change(ref p));",10,0,"static int Observe(in int value,int n)=>value+n;");
        yield return Case("nested_property","Nested value=new(new Point(3,4),Flag.Max); Point p=value.Point; return p.Sum();",7);
        yield return Case("nested_temporary","return new Nested(new Point(3,4),Flag.One).Point.Sum();",7);
        yield return Case("mixed","Mixed value=new(255,7,(char)65535,true); return value.Byte+value.Number+(int)value.Character+(value.Bit?1:0)-65530;",268);
        yield return Case("with_one","Point a=new(3,4); Point b=a with {X=7}; return b.X+a.X;",10);
        yield return Case("with_empty","Point a=new(3,4); Point b=a with {}; return b.Sum();",7);
        yield return Case("with_order","Point a=new(3,4); int n=0; var b=a with {Y=Next(ref n),X=Next(ref n)}; return b.X*10+b.Y+n;",23);
        yield return Case("with_source_once","int n=0; var b=Make(ref n) with {X=Next(ref n)}; return b.X+b.Y+n;",8);
        yield return Case("with_snapshot","Point a=new(3,4); var b=a with {Y=Change(ref a)}; return b.X*10+b.Y+a.X;",46);
        yield return Case("with_nested","Nested a=new(new Point(3,4),Flag.One); var b=a with {Point=a.Point with {X=7},Flag=Flag.Max}; return b.Point.Sum()+(int)b.Flag-250;",16);
        yield return Case("with_return","Point a=new(1,2); Point b=a.Shift(2); return b.Sum();",7);
        yield return Case("equality","Point a=new(3,4); Point b=new(3,4); return a==b && a.Equals(b) && !(a!=b)?7:0;",7);
        yield return Case("inequality","Point a=new(3,4); Point b=new(3,5); return a!=b && !a.Equals(b)?7:0;",7);
        yield return Case("equality_snapshot","Point a=new(3,4); return a==Alter(ref a)?7:0;",7,0,"static Point Alter(ref Point value) { value=new(9,10); return new(3,4); }");
        yield return Case("nested_equality","Nested a=new(new Point(3,4),Flag.Max); var b=a with {}; return a==b && a!=(b with {Flag=Flag.One})?7:0;",7);
        yield return Case("empty_equality","Empty a=new(); Empty b=new(); return a==b && a.Equals(b) && a.GetHashCode()==0?7:0;",7);
        yield return Case("hash_scalars","Point a=new(3,4); int hash=unchecked(3*-1521134295+4); return a.GetHashCode()==hash?7:0;",7);
        yield return Case("hash_mixed","Mixed a=new(255,-7,(char)65535,true); int h=unchecked(((255*-1521134295-7)*-1521134295-1)*-1521134295+1); return a.GetHashCode()==h?7:0;",7);
        yield return Case("hash_nested","Nested a=new(new Point(3,4),Flag.Max); int h=unchecked((3*-1521134295+4)*-1521134295+255); return a.GetHashCode()==h?7:0;",7);
        yield return Case("deconstruct","Point a=new(3,4); int x,y; a.Deconstruct(out x,out y); return x+y;",7);
        yield return Case("deconstruct_mixed","Mixed a=new(1,2,(char)3,true); byte b; int n; char c; bool f; a.Deconstruct(out b,out n,out c,out f); return b+n+c+(f?1:0);",7);
        yield return Case("array","Point[] a={new(3,4),new(5,6)}; a[1]=a[0] with {X=7}; return a[1].Sum();",11,1);
        yield return Case("array_defaults","Point[] a=new Point[2]; a[1]=new(3,4); return a[0].Sum()+a[1].Sum();",7,1);
        yield return Case("array_foreach","Point[] a={new(1,2),new(2,2)}; int n=0; foreach(var value in a) n+=value.Sum(); return n;",7,1);
        yield return Case("span","Point[] a={new(1,2)}; Span<Point> view=a; view[0]=view[0] with {Y=6}; return view[0].Sum();",7,1);
        yield return Case("list","List<Point> a=new(2); a.Add(new(1,2)); a.Add(new(2,2)); int n=0; foreach(var item in a) n+=item.Sum(); return n;",7,1);
        yield return Case("class_field","Holder h=new(){Value=new(3,4)}; h.Value=h.Value with {X=7}; return h.Value.Sum();",11,1);
        yield return Case("option","var value=Option<Point>.Some(new(3,4)); Point p=value.Unwrap(); return p.Sum();",7);
        yield return Case("variant_equality","var a=new VariantRecord(Option<int>.Some(7),Result<int,bool>.Err(true)); var b=new VariantRecord(Option<int>.Some(7),Result<int,bool>.Err(true)); return a==b && a!=(b with {Item=Option<int>.None})?7:0;",7);
        yield return Case("variant_inactive","var a=new VariantRecord(Option<int>.None,Result<int,bool>.Ok(7)); var b=new VariantRecord(Option<int>.None,Result<int,bool>.Ok(7)); return a==b && a!=(b with {Outcome=Result<int,bool>.Err(false)})?7:0;",7);
        yield return Case("variant_initializer","var a=new VariantRecord {Outcome=Result<int,bool>.Ok(7)}; return a.Item.IsNone?a.Outcome.Unwrap():0;",7);
        yield return Case("aggregate_property_snapshot","PlainRecord p=new(new Plain {X=3,Y=4}); Plain value=p.Value; value.X=9; return p.Value.X+value.Y;",7);
        yield return Case("aggregate_argument_snapshot","PlainRecord p=new(new Plain {X=3,Y=4}); return ObservePlain(p.Value,ReplacePlain(ref p));",10,0,"static int ObservePlain(in Plain value,int n)=>value.X+n; static int ReplacePlain(ref PlainRecord p){p=new(new Plain {X=99,Y=99});return 7;}");
        yield return Case("plain_struct_equality","var a=new PlainRecord(new Plain {X=3,Y=4}); var b=new PlainRecord(new Plain {X=3,Y=4}); return a==b && (a with {Value=new Plain {X=0,Y=1}})!=b?7:0;",7);
    }

    public static IEnumerable<object[]> Invalid()
    {
        foreach(var body in new[] {
            "Nested p=new(new Point(1,2),Flag.One); ref readonly int n=ref p.Point.X; return n;",
            "PlainRecord p=new(new Plain()); Mutate(ref p.Value.X); return 0;",
            "PlainRecord p=new(new Plain()); Set(out p.Value.X); return 0;",
            "PlainRecord p=new(new Plain()); ref Plain n=ref p.Value; return 0;",
            "Point p=new(1,2); p.X=3; return 0;", "Point p=new(1,2); p.X++; return 0;",
            "Point p=new(1,2); p.X+=1; return 0;", "Point p=new(1,2); ref int n=ref p.X; return n;",
            "Point p=new(1,2); ref readonly int n=ref p.X; return n;", "Point p=new(1,2); return ReadInt(in p.X);",
            "Point p=new(1,2); Set(out p.X); return 0;", "Point p=new(1,2); Mutate(ref p.X); return 0;",
            "Nested n=new(new Point(1,2),Flag.One); n.Point=new(3,4); return 0;",
            "PlainRecord p=new(new Plain()); p.Value.X=7; return 0;",
            "Point p=new(1); return 0;", "Point p=new(1,2,3); return 0;", "Point p=new(X:1,X:2); return 0;",
            "Point p=new(Y:1,2); return 0;", "Point p=new(Missing:1,Y:2); return 0;",
            "Point p=new(1,2){X=3,X=4}; return 0;", "Point p=new(1,2); var q=p with {X=3,X=4}; return 0;",
            "Point p=new(1,2); var q=p with {Missing=3}; return 0;", "Point p=new(1,2); var q=p with {X=true}; return 0;",
            "Point p=new(1,2); int x; p.Deconstruct(out x); return 0;", "Point p=new(1,2); return p==1?1:0;",
            "Point p=new(1,2); return p.Equals();", "Point p=new(1,2); return p.Sum(1);",
        }) yield return [Source(body,"static void Set(out int n){n=7;} static void Mutate(ref int n){n++;}")];
        yield return [Source("return 0;",declarations:"readonly record struct R(int X) { public void Change(){ X=7; } }")];
        yield return [Source("return 0;",declarations:"readonly record struct R(int X) { public void Change(){ this=new(7); } }")];
        yield return [Source("return 0;",declarations:"readonly record struct R(int X) { public ref readonly int Peek()=>ref X; }")];
    }

    private static object[] Case(string name,string body,int expected,int allocations=0,string helpers="") => [name,Source(body,helpers),expected,allocations];
    public static IEnumerable<object[]> Native()=>All().SelectMany(c=>new[]{c.Concat(new object[]{false}).ToArray(),c.Concat(new object[]{true}).ToArray()});
}

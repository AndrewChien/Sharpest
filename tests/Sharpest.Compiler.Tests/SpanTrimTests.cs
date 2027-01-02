using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class SpanTrimTests
{
    private const string Row = "struct Row:IEquatable<Row>{public int Key,Tag;public readonly bool Equals(Row other)=>Key==other.Key;}";
    private static string Source(string body, string types = "", string methods = "") =>
        "using System;" + types + "static class Program{static int Main(){" + body + "}" + methods + "}";
    private static object[] Case(string name, string body, int allocations = 0, string types = "", string methods = "") =>
        [name, Source(body, types, methods), allocations];

    public static IEnumerable<object[]> Values()
    {
        yield return Case("element_edges", "Span<int> data=stackalloc int[]{0,0,1,7,0};var both=data.Trim(0);if(both.Length!=2||both[1]!=7)return 1;var head=data.TrimStart(trimElement:0);if(head.Length!=3||head[1]!=7)return 2;var tail=data.TrimEnd(0);return tail.Length==4&&tail[3]==7?7:0;");
        yield return Case("readonly", "ReadOnlySpan<int> data=[0,1,7,0];var result=data.Trim(0);return result.Length==2&&result[1]==7&&data.TrimStart(0).Length==3&&data.TrimEnd(0).Length==3?7:0;");
        yield return Case("set_edges", "Span<int> data=stackalloc int[]{1,2,7,2,1};ReadOnlySpan<int> ends=[1,2];var result=data.Trim(ends);return result.Length==1&&result[0]==7&&data.TrimStart(trimElements:ends).Length==3&&data.TrimEnd(ends).Length==3?7:0;");
        yield return Case("array_set", "int[] data=[0,1,7,0],ends=[0,1];var result=data.AsSpan().Trim(ends);return result.Length==1&&result[0]==7?7:0;", 2);
        yield return Case("empty_source", "Span<int> data=Span<int>.Empty;ReadOnlySpan<int> ends=[0,1];return data.Trim(0).Length==0&&data.TrimStart(ends).Length==0&&data.TrimEnd(ends).Length==0?7:0;");
        yield return Case("empty_set", "Span<int> data=stackalloc int[]{0,7,0};ReadOnlySpan<int> ends=ReadOnlySpan<int>.Empty;return data.Trim(ends).Length==3&&data.TrimStart(ends).Length==3&&data.TrimEnd(ends).Length==3?7:0;");
        yield return Case("all_elements", "Span<int> data=stackalloc int[]{0,0,0};return data.Trim(0).Length==0&&data.TrimStart(0).Length==0&&data.TrimEnd(0).Length==0?7:0;");
        yield return Case("all_set", "ReadOnlySpan<int> data=[1,2,1];return data.Trim([1,2]).Length==0&&data.TrimStart([1,2]).Length==0&&data.TrimEnd([1,2]).Length==0?7:0;");
        yield return Case("no_match", "ReadOnlySpan<int> data=[1,7,1];return data.Trim(0).Length==3&&data.TrimStart([0,2]).Length==3&&data.TrimEnd(0).Length==3?7:0;");
        yield return Case("interior_preserved", "ReadOnlySpan<int> data=[0,1,0,7,0];var result=data.Trim(0);return result.Length==3&&result[1]==0&&result[2]==7?7:0;");
        yield return Case("writable_result", "Span<int> data=stackalloc int[]{0,1,0};var result=data.Trim(0);result[0]=7;return data[1];");
        yield return Case("scalar_reads_receiver", "Span<int> data=stackalloc int[]{0,7,0};var result=data.Trim(data[0]);return result.Length==1?result[0]:0;");
        yield return Case("readonly_overlap", "ReadOnlySpan<int> data=[0,7,0];var result=data.Trim(data[..1]);return result.Length==1?result[0]:0;");
        yield return Case("byte", "Span<byte> data=stackalloc byte[]{255,7,255};return data.Trim((byte)255)[0]==7&&data.Trim([(byte)255]).Length==1?7:0;");
        yield return Case("bool", "ReadOnlySpan<bool> data=[false,true,false];return data.Trim(false).Length==1&&data.Trim([false])[0]?7:0;");
        yield return Case("wide", "ReadOnlySpan<ulong> data=[ulong.MaxValue,7UL,ulong.MaxValue];return data.Trim(ulong.MaxValue)[0]==7&&data.Trim([ulong.MaxValue]).Length==1?7:0;");
        yield return Case("float", "Span<float> data=stackalloc float[]{float.NaN,-0f,7,0f,-float.NaN};return data.Trim(float.NaN).Length==3&&data.Trim([-float.NaN,0f]).Length==1?7:0;");
        yield return Case("double", "ReadOnlySpan<double> data=[-double.NaN,-0.0,7,0.0,double.NaN];var result=data.Trim([double.NaN,0.0]);return result.Length==1&&result[0]==7?7:0;");
        yield return Case("equatable", "Span<Row> data=stackalloc Row[]{new(){Key=0,Tag=9},new(){Key=7,Tag=70},new(){Key=0,Tag=99}};var result=data.Trim(new Row{Key=0});return result.Length==1&&result[0].Tag==70?7:0;", types: Row);
        yield return Case("equatable_set", "ReadOnlySpan<Row> data=[new(){Key=0},new(){Key=7},new(){Key=1}];ReadOnlySpan<Row> ends=[new(){Key=0},new(){Key=1}];return data.Trim(ends)[0].Key;", types: Row);
        yield return Case("zero_size", "Span<Unit> data=stackalloc Unit[3];return data.Trim(default(Unit)).Length==0&&data.TrimStart([new Unit()]).Length==0?7:0;",
            types: "struct Unit:IEquatable<Unit>{public readonly bool Equals(Unit other)=>true;}");
        yield return Case("whitespace", "Span<char> data=stackalloc char[]{' ','\\t','7','\\r','\\n'};var result=data.Trim();return result.Length==1&&result[0]=='7'&&data.TrimStart().Length==3&&data.TrimEnd().Length==3?7:0;");
        yield return Case("readonly_char_names", "ReadOnlySpan<char> data=['x','7','y'];return data.Trim(trimChars:['x','y'])[0]=='7'&&data.TrimStart(trimChar:'x').Length==2&&data.TrimEnd(trimChar:'y').Length==2?7:0;");
        yield return Case("readonly_char_empty_specialized", "ReadOnlySpan<char> data=[' ','7',' '];ReadOnlySpan<char> empty=ReadOnlySpan<char>.Empty;return data.Trim(empty).Length==1&&data.TrimStart(trimChars:empty).Length==2&&data.TrimEnd(empty).Length==2?7:0;");
        yield return Case("readonly_char_empty_generic", "ReadOnlySpan<char> data=[' ','7',' '];return data.Trim(trimElements:ReadOnlySpan<char>.Empty).Length==3?7:0;");
        yield return Case("mutable_char_empty_generic", "Span<char> data=stackalloc char[]{' ','7',' '};return data.Trim(ReadOnlySpan<char>.Empty).Length==3?7:0;");
        yield return Case("char_no_implicit_whitespace", "ReadOnlySpan<char> data=[' ','7',' '];return data.Trim('x').Length==3&&data.Trim(['x']).Length==3?7:0;");
        yield return Case("generic_return", "Span<Row> data=stackalloc Row[]{new(){Key=0},new(){Key=7},new(){Key=0}};var result=Cut<Row>(data,default(Row));return result.Length==1?result[0].Key:0;", types: Row,
            methods: "static Span<T> Cut<T>(Span<T> data,T value)where T:unmanaged,IEquatable<T> =>data.Trim(value);");
        yield return Case("candidate_does_not_escape", "int[] data=[0,7,0];var result=Cut(data);return result[0];", 2,
            methods: "static ReadOnlySpan<int> Cut(ReadOnlySpan<int> data){int[] ends=[0];return data.Trim(ends);}");
        yield return Case("last_use_restores_source", "int[] data=[0,7,0];var result=data.AsSpan().Trim(0);int saved=result[0];data=[9];return saved;", 2);
        yield return Case("saved_temporary_owner", "int[] owner=Make();return owner.AsSpan().Trim(0)[0];", 1, methods: "static int[] Make()=>[0,7,0];");
        yield return Case("once_and_textual_order", "int[] owner=[0,7,0];int trace=0;int result=Data(owner.AsSpan(),ref trace).Trim(Value(ref trace))[0];return result==7&&trace==12?7:0;", 1,
            methods: "static Span<int> Data(Span<int> source,ref int trace){trace=trace*10+1;return source;}static int Value(ref int trace){trace=trace*10+2;return 0;}");
        yield return Case("empty_evaluates_set", "int calls=0;var result=ReadOnlySpan<int>.Empty.Trim(Values(ref calls));return calls==1&&result.Length==0?7:0;", 1,
            methods: "static int[] Values(ref int calls){calls++;return [0];}");
        yield return Case("conditional_and_switch", "ReadOnlySpan<int> data=[0,7,1];bool choose=true;int key=1;return data.Trim(choose?[0,1]:[9])[0]==7&&data.Trim(key switch{1=>[0,1],_=>[9]}).Length==1?7:0;");
        yield return Case("named_default_element", "ReadOnlySpan<int> data=[0,7,0];return data.Trim(trimElement:default)[0];");
        yield return Case("unrelated_extension", "return 7.Trim();", types: "static class More{public static int Trim(this int value)=>value;}");
        yield return Case("user_member", "Other value=default;return value.TrimStart(7);", types: "struct Other{public int TrimStart(int value)=>value;}");
    }

    [Theory] [MemberData(nameof(Values))]
    public void Trimmed_views_match_fixed_csharp_without_allocating_results(string name, string source, int allocations)
    {
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, $"{name}: {string.Join("\n", compilation.Diagnostics)}");
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
        Assert.Equal(0, result.ReallocationCount);
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Fact]
    public void Character_whitespace_matches_the_fixed_runtime_set()
    {
        var source = Source("""
            ReadOnlySpan<char> spaces=['\t','\n','\v','\f','\r',' ','\u0085','\u00A0','\u1680','\u2000','\u2001','\u2002','\u2003','\u2004','\u2005','\u2006','\u2007','\u2008','\u2009','\u200A','\u2028','\u2029','\u202F','\u205F','\u3000'];
            Span<char> data=stackalloc char[3];
            for(int i=0;i<spaces.Length;i++){char value=spaces[i];data[0]=value;data[1]='7';data[2]=value;var result=data.Trim();if(result.Length!=1||result[0]!='7')return 1;}
            ReadOnlySpan<char> others=['\0','\u180E','\u200B','\uFEFF','\uD800'];
            for(int i=0;i<others.Length;i++){char value=others[i];data[0]=value;data[1]='7';data[2]=value;if(data.Trim().Length!=3)return 2;}
            return 7;
            """);
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(0, result.AllocationCount);
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Fact]
    public void Mutable_equality_uses_fresh_snapshots_and_preserves_its_allocations()
    {
        var source = Source("Span<Row> data=stackalloc Row[]{new(){Key=0},new(){Key=7},new(){Key=0}};ReadOnlySpan<Row> ends=[new(){Key=0}];{var result=data.Trim(default(Row));if(result.Length!=1||result[0].Key!=7)return 1;}ReadOnlySpan<Row> read=data;var copy=read.Trim(ends);return copy.Length==1&&copy[0].Key==7&&data[0].Key==0&&data[1].Key==7&&data[2].Key==0&&data[0].Calls==0&&ends[0].Calls==0?7:0;",
            "struct Row:IEquatable<Row>{public int Key,Calls;public bool Equals(Row other){Calls++;if(Calls!=1){int zero=0;return 1/zero==0;}int[] effect=new int[1];effect[0]=Key==other.Key?1:0;Key=999;other.Key=888;return effect[0]!=0;}}");
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(8, result.AllocationCount);
        Assert.Equal(8, result.DropCount);
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Fact]
    public void Returned_view_borrows_only_the_source_and_reuses_the_concrete_helper()
    {
        var compilation = FrontendTests.Compile(Source("Span<int> data=stackalloc int[]{0,7,0};ReadOnlySpan<int> ends=[0];{var first=data.Trim(ends);if(first[0]!=7)return 1;}var second=data.Trim(ends);return second[0];"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(7, compilation.Interpret());
        var function = Assert.Single(compilation.Hir!.Functions, body => body.Symbol.Container == "<SpanTrim>").Symbol;
        var source = Assert.Single(function.BorrowReturnSources);
        Assert.Equal(0, source.ParameterIndex);
        Assert.Empty(source.Fields);
    }

    [Theory]
    [InlineData("Span<int> data=stackalloc int[1];data.Trim();", "", "SHP3045")]
    [InlineData("Span<int> data=stackalloc int[1];data.Trim(0,1);", "", "SHP3045")]
    [InlineData("Span<int> data=stackalloc int[1];data.TrimStart<int>(0);", "", "SHP3045")]
    [InlineData("Span<int> data=stackalloc int[1];data.TrimEnd(value:0);", "", "SHP3045")]
    [InlineData("int value=0;Span<int> data=stackalloc int[1];data.Trim(ref value);", "", "SHP3045")]
    [InlineData("Span<int> data=stackalloc int[1];data.Trim(default);", "", "SHP3054")]
    [InlineData("Span<int> data=stackalloc int[1];byte[] ends=[0];data.Trim(ends);", "", "SHP1004")]
    [InlineData("ReadOnlySpan<int> data;data.Trim(0);", "", "SHP3013")]
    [InlineData("int[] data;data.AsSpan().Trim(0);", "", "SHP2001")]
    [InlineData("int[] data=[0,7];int[] moved=data;data.AsSpan().Trim(0);", "", "OWN2001")]
    [InlineData("int[] data=[0,7];var result=data.AsSpan().Trim(0);data=[9];return result[0];", "", "OWN2002")]
    [InlineData("int[] data=[0,7];data.AsSpan().Trim(Replace(ref data));", "static int Replace(ref int[] data){data=[9];return 0;}", "OWN2002")]
    [InlineData("ReadOnlySpan<int> data=[0,7];var result=data.Trim(0);result[0]=9;", "", "SHP3006")]
    [InlineData("return Make().AsSpan().Trim(0)[0];", "static int[] Make()=>[0,7,0];", "SHP3010")]
    [InlineData("", "static ReadOnlySpan<int> Bad(){int[] data=[0,7];return data.AsSpan().Trim(0);}", "SHP3010")]
    [InlineData("", "static ReadOnlySpan<int> Bad(ReadOnlySpan<int> data){Span<int> local=stackalloc int[1];return local.Trim(0);}", "SHP3010")]
    [InlineData("", "static ReadOnlySpan<T> Bad<T>(ReadOnlySpan<T> data,T value)where T:unmanaged=>data.Trim(value);", "SHP3045")]
    public void Invalid_shapes_types_states_and_result_lifetimes_are_rejected(string body, string methods, string code)
    {
        var compilation = FrontendTests.Compile(Source(body + "return 0;", methods: methods));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("struct Row{public bool Equals(Row other)=>true;}", "SHP3045")]
    [InlineData("struct Row:IEquatable<Row>{public int[] Storage;public bool Equals(Row other)=>true;}", "SHP3057")]
    public void Trim_requires_the_nominal_equality_contract_and_copy_elements(string types, string code)
    {
        var compilation = FrontendTests.Compile(Source("ReadOnlySpan<Row> data=[];data.Trim(default(Row));return 0;", types));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
    }

    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Native_trim_preserves_permissions_whitespace_and_default_equality(bool optimize)
    {
        var compilation = FrontendTests.Compile(Source("""
            Span<int> data=stackalloc int[]{0,1,7,0};var result=data.Trim(0);if(result.Length!=2)return 1;result[0]=3;if(data[1]!=3)return 2;
            ReadOnlySpan<char> text=['\u3000','7','\u00A0'];var token=text.Trim();if(token.Length!=1||token[0]!='7')return 3;
            Span<double> numbers=stackalloc double[]{double.NaN,-0.0,7,0.0,-double.NaN};var value=numbers.Trim([double.NaN,0.0]);if(value.Length!=1||value[0]!=7)return 4;
            Span<Unit> empty=stackalloc Unit[3];return empty.Trim(default(Unit)).Length==0?7:0;
            """, "struct Unit:IEquatable<Unit>{public readonly bool Equals(Unit other)=>true;}"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "trim.exe"), optimize);
        Assert.Equal(7, (await ProcessRunner.RunAsync(build.ExecutablePath, [], timeout: TimeSpan.FromSeconds(10))).ExitCode);
    }

    [WindowsTheory] [InlineData(true)]
    public async Task Native_unused_result_preserves_equality_panic(bool optimize)
    {
        var compilation = FrontendTests.Compile(Source("Span<Row> data=stackalloc Row[1];data.Trim(default(Row));return 1;",
            "struct Row:IEquatable<Row>{public readonly bool Equals(Row other){int zero=0;return 1/zero==0;}}"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Throws<SharpestPanicException>(() => compilation.Interpret());
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "panic.exe"), optimize);
        Assert.Equal(70, (await ProcessRunner.RunAsync(build.ExecutablePath, [], timeout: TimeSpan.FromSeconds(10))).ExitCode);
    }
}

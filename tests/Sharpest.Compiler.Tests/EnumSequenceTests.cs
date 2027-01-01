using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class EnumSequenceTests
{
    public static IEnumerable<object[]> Types()
    {
        yield return ["sbyte", "sbyte.MinValue", "0", "sbyte.MaxValue", "i8_s"];
        yield return ["byte", "0", "128", "byte.MaxValue", "i8_u"];
        yield return ["short", "short.MinValue", "0", "short.MaxValue", "i16_s"];
        yield return ["ushort", "0", "32768", "ushort.MaxValue", "i16_u"];
        yield return ["int", "int.MinValue", "0", "int.MaxValue", "i32_s"];
        yield return ["uint", "0", "2147483648u", "uint.MaxValue", "i32_u"];
        yield return ["long", "long.MinValue", "0", "long.MaxValue", "i64_s"];
        yield return ["ulong", "0", "9223372036854775808ul", "ulong.MaxValue", "i64_u"];
    }

    private static string Source(string type, string low, string middle, string high, string body, string methods = "", string declarations = "") =>
        "using System;using System.Collections.Generic;" +
        $"enum E:{type}{{High={high},Middle={middle},Alias=Middle,Low={low}}}" +
        "enum Other{One=1}" + declarations + "static class Program{static int Main(){" + body + "}" + methods + "}";

    private const string ArrayAndListBody = """
        E[] values={E.High,E.Low,E.Middle};
        Array.Sort(values);
        if(values[0]!=E.Low||values[1]!=E.Middle||values[2]!=E.High)return 1;
        E missing=E.Middle+1;
        if(Array.BinarySearch(values,E.Low)!=0||Array.BinarySearch(values,E.Alias)!=1||Array.BinarySearch(values,E.High)!=2||Array.BinarySearch(values,missing)!=~2)return 2;
        List<E> list=new(9){E.High,E.Low,E.Middle};list.Sort();
        if(list[0]!=E.Low||list[2]!=E.High||list.Count!=3||list.Capacity!=9)return 3;
        if(list.BinarySearch(E.Low)!=0||list.BinarySearch(E.Alias,null)!=1||list.BinarySearch(E.High,default)!=2||list.BinarySearch(missing)!=~2)return 4;
        E[] range={E.High,E.High,E.Low,E.Middle,E.Low};Array.Sort(range,1,3);
        if(range[0]!=E.High||range[1]!=E.Low||range[2]!=E.Middle||range[3]!=E.High||range[4]!=E.Low)return 5;
        if(Array.BinarySearch(range,1,3,E.Low)!=1||Array.BinarySearch(range,1,3,E.Alias)!=2||Array.BinarySearch(range,1,3,missing)!=~3||Array.BinarySearch(range,5,0,E.High)!=~5)return 6;
        List<E> window=new(9){E.High,E.High,E.Low,E.Middle,E.Low};window.Sort(1,3,null);
        if(window[0]!=E.High||window[1]!=E.Low||window[2]!=E.Middle||window[3]!=E.High||window[4]!=E.Low)return 8;
        window.Sort(1,3,default);
        if(window.BinarySearch(1,3,E.Alias,null)!=2||window.BinarySearch(1,3,missing,default)!=~3||window.BinarySearch(5,0,E.High,null)!=~5)return 9;
        E[] duplicates={E.High,missing,E.Middle,E.Low,E.Alias};Array.Sort(duplicates);
        int alias=Array.BinarySearch(duplicates,E.Alias);
        if(alias<1||alias>2||duplicates[3]!=missing||Array.BinarySearch(duplicates,missing)!=3)return 10;
        E[] empty=Array.Empty<E>();Array.Sort(empty);
        return Array.BinarySearch(empty,E.Middle)==~0?7:11;
        """;

    private const string SpanBody = """
        E unnamed=E.Middle+1;
        Span<E> values=stackalloc E[]{E.High,unnamed,E.Low,E.Middle,E.Alias};values.Sort();
        if(values[0]!=E.Low||values[1]!=E.Middle||values[2]!=E.Middle||values[3]!=unnamed||values[4]!=E.High)return 1;
        int alias=values.BinarySearch(E.Alias);
        if(alias<1||alias>2||values.BinarySearch(unnamed)!=3||values.BinarySearch(E.Middle+2)!=~4)return 2;
        ReadOnlySpan<E> read=values;
        if(read.BinarySearch(E.Low)!=0||read.BinarySearch(E.High)!=4||read[1..4].BinarySearch(E.Low)!=~0||read[1..4].BinarySearch(E.High)!=~3)return 3;
        Span<E> many=stackalloc E[33];
        for(int i=0;i<33;i++)many[i]=i%3==0?E.High:i%3==1?E.Middle:E.Low;
        many.Sort();for(int i=0;i<11;i++)if(many[i]!=E.Low||many[i+11]!=E.Middle||many[i+22]!=E.High)return 4;
        Span<E>.Empty.Sort();
        return ReadOnlySpan<E>.Empty.BinarySearch(E.Middle)==~0?7:5;
        """;

    private static Compilation Check(string source, int allocations)
    {
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var result=compilation.InterpretWithResources();
        Assert.Equal(7,result.ExitCode);
        Assert.Equal(allocations,result.AllocationCount);
        Assert.Equal(allocations,result.DropCount);
        Assert.Equal(0,result.ReallocationCount);
        Assert.NotEmpty(compilation.EmitLlvm());
        return compilation;
    }

    [Theory] [MemberData(nameof(Types))]
    public void Array_and_list_orders_match_common_csharp(string type,string low,string middle,string high,string kind)
    {
        _=kind;
        var source=Source(type,low,middle,high,ArrayAndListBody);
        Assert.Equal(7,CSharpDifferentialTests.ExecuteCSharp(source));
        Check(source,5);
    }

    [Theory] [MemberData(nameof(Types))]
    public void Spans_order_open_enum_values_without_allocating(string type,string low,string middle,string high,string kind)
    {
        _=kind;
        Check(Source(type,low,middle,high,SpanBody),0);
    }

    private const string GenericMethods = """
        static int Find<T>(in T[] data,T value)where T:unmanaged=>Array.BinarySearch(data,value);
        static void Order<T>(ref T[] data)where T:unmanaged{Array.Sort<T>(data);}
        static void OrderSpan<T>(Span<T> data)where T:unmanaged{data.Sort();}
        static void OrderRange<T>(ref List<T> data)where T:unmanaged{data.Sort(1,3,null);}
        """;

    [Theory] [MemberData(nameof(Types))]
    public void Unmanaged_templates_check_the_actual_enum_type(string type,string low,string middle,string high,string kind)
    {
        _=kind;
        var source=Source(type,low,middle,high,"""
            E[] values={E.High,E.Low,E.Middle};Order(ref values);
            if(Find(in values,E.Alias)!=1||Find(in values,E.Middle+1)!=~2)return 1;
            Span<E> data=stackalloc E[]{E.High,E.Low,E.Middle};OrderSpan(data);
            List<E> list=new(5){E.High,E.High,E.Low,E.Middle,E.Low};OrderRange(ref list);
            return data[0]==E.Low&&data[2]==E.High&&list[0]==E.High&&list[1]==E.Low&&list[3]==E.High&&list[4]==E.Low?7:0;
            """,GenericMethods);
        Assert.Equal(7,CSharpDifferentialTests.ExecuteCSharp(source));
        Check(source,2);
    }

    [Theory] [MemberData(nameof(Types))]
    public void Helpers_share_underlying_integer_order_and_storage(string type,string low,string middle,string high,string kind)
    {
        var compilation=Check(Source(type,low,middle,high,$$"""
            Span<E> values=stackalloc E[]{E.High,E.Low,E.Middle};values.Sort();
            Span<{{type}}> numbers=stackalloc {{type}}[]{ {{high}},{{low}},{{middle}} };numbers.Sort();
            return values.BinarySearch(E.Middle)==1&&numbers.BinarySearch(({{type}}){{middle}})==1?7:0;
            """),0);
        var llvm=compilation.EmitLlvm();
        Assert.Equal(1,llvm.Split("define internal void @sharpest_sort_"+kind+"(").Length-1);
        Assert.Equal(1,llvm.Split("define internal i32 @sharpest_binary_search_"+kind+"(").Length-1);
        var parts=kind.Split('_');
        Assert.Contains($"%less = icmp {parts[1]}lt {parts[0]} %left, %right",llvm);
        Assert.Contains($"%less = icmp {parts[1]}lt {parts[0]} %item, %value",llvm);
    }

    [Fact]
    public void Direct_span_enum_search_is_an_explicit_extension_to_csharp()
    {
        var source=Source("int","-7","0","7","ReadOnlySpan<E> values=[E.Low,E.Middle,E.High];return values.BinarySearch(E.Middle)==1?7:0;");
        var reference=CSharpCompilation.Create("EnumSpanReference",
            [CSharpSyntaxTree.ParseText(source,new CSharpParseOptions(LanguageVersion.CSharp12))],
            [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        Assert.Contains(reference.GetDiagnostics(),diagnostic=>diagnostic.Id=="CS0315");
        Check(source,0);
    }

    [Fact]
    public void Shared_search_borrow_ends_before_mutation_and_move()
    {
        Check(Source("int","-7","0","7","""
            E[] values={E.High,E.Low,E.Middle};Array.Sort(values);
            ref readonly E[] read=ref values;int found=Read(in read);
            values[0]=E.High;E[] moved=values;
            return found==1&&moved[0]==E.High?7:0;
            ""","static int Read(in E[] values)=>Array.BinarySearch(values,E.Middle);"),1);
    }

    [Theory]
    [InlineData("E[] values={E.Low};return Array.BinarySearch(values,Other.One);","")]
    [InlineData("Span<E> values=stackalloc E[]{E.Low};return values.BinarySearch(1);","")]
    [InlineData("List<E?> values=new();values.Sort();return 0;","")]
    [InlineData("E[] values={E.High,E.Low};ref readonly E[] read=ref values;Array.Sort(read);return 0;","")]
    [InlineData("E[] values={E.Low};ReadOnlySpan<E> read=values;Array.Sort(values);return (int)read[0];","")]
    [InlineData("E[] values={E.Low};return Array.BinarySearch(values,Change(ref values));","static E Change(ref E[] values){values[0]=E.High;return E.High;}")]
    [InlineData("Row[] values=Array.Empty<Row>();Order(values);return 0;","static void Order<T>(T[] values)where T:unmanaged{Array.Sort(values);}")]
    public void Enum_support_preserves_type_and_borrow_boundaries(string body,string methods)
    {
        var compilation=FrontendTests.Compile(Source("int","-7","0","7",body,methods,"struct Row{public int Key;}"));
        Assert.False(compilation.Success);
    }

    [WindowsTheory] [InlineData(true)]
    public async Task Native_short_combination_covers_each_signed_and_unsigned_storage(bool optimize)
    {
        var declarations=new List<string>();var methods=new List<string>();var calls=new List<string>();int index=0;
        foreach(var row in Types())
        {
            string type=(string)row[0],low=(string)row[1],middle=(string)row[2],high=(string)row[3];
            declarations.Add($"enum E{index}:{type}{{High={high},Middle={middle},Alias=Middle,Low={low}}}");
            methods.Add($"static int Check{index}(){{"+Regex.Replace(ArrayAndListBody,@"\bE\b",$"E{index}")+"}");
            methods.Add($"static int Span{index}(){{"+Regex.Replace(SpanBody,@"\bE\b",$"E{index}")+"}");
            calls.Add($"if(Check{index}()!=7||Span{index}()!=7)return {index+20};");index++;
        }
        var source="using System;using System.Collections.Generic;"+string.Join("",declarations)+
            "static class Program{static int Main(){"+string.Join("",calls)+"return 7;}"+string.Join("",methods)+"}";
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,"enums.exe"),optimize:optimize);
        Assert.Equal(7,(await ProcessRunner.RunAsync(build.ExecutablePath,[],timeout:TimeSpan.FromSeconds(10))).ExitCode);
    }
}

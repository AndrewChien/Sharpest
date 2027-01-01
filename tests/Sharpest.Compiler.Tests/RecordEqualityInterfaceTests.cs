using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class RecordEqualityInterfaceTests
{
    private static string Source(string body,string types="readonly record struct Row(int Key);",string methods="",string imports="using System;using System.Collections.Generic;") =>
        imports+types+"static class Program{static int Main(){"+body+"}"+methods+"}";
    private static object[] Case(string name,string body,int allocations=0,string types="readonly record struct Row(int Key);",string methods="",string imports="using System;using System.Collections.Generic;") =>
        [name,Source(body,types,methods,imports),allocations];

    public static IEnumerable<object[]> Values()
    {
        yield return Case("array","Row[] data={new(7),new(1),new(7)};return Array.IndexOf(data,new Row(7),1)==2&&Array.LastIndexOf(data,new Row(7),1)==0?7:0;",1);
        yield return Case("span","Span<Row> data=stackalloc Row[]{new(7),new(1),new(7)};ReadOnlySpan<Row> read=data;return data.IndexOf(new Row(7))==0&&read.LastIndexOf(new Row(7))==2&&read.Contains(new Row(1))&&read.SequenceEqual(read)?7:0;");
        yield return Case("multi_value","ReadOnlySpan<Row> data=[new(7),new(1),new(7)];ReadOnlySpan<Row> needles=[new(9),new(1)];return data.IndexOfAny(new Row(9),new Row(1))==1&&data.IndexOfAny(needles)==1&&data.LastIndexOfAny(new Row(1),new Row(7))==2?7:0;");
        yield return Case("list_remove","List<Row> data=new(3){new(7),new(1),new(7)};if(data.IndexOf(new Row(7),1)!=2||data.LastIndexOf(new Row(7))!=2||!data.Contains(new Row(1)))return 1;return data.Remove(new Row(7))&&data.Count==2&&data[0].Key==1&&data[1].Key==7?7:0;",1);
        yield return Case("constraint_call","Row a=new(7),b=new(7);return Same(a,b)&&!Same(a,new Row(1))?7:0;",methods:"static bool Same<T>(T a,T b)where T:unmanaged,IEquatable<T> =>a.Equals(b);");
        yield return Case("constraint_type","Box<Row> data=new(){Value=new Row(7)};return data.Same(new Row(7))?7:0;",types:"readonly record struct Row(int Key);struct Box<T>where T:unmanaged,IEquatable<T>{public T Value;public bool Same(T other)=>Value.Equals(other);}");
        yield return Case("generic_record","Pair<int>[] data={new(7,1),new(3,4),new(7,1)};return Array.LastIndexOf(data,new Pair<int>(7,1))==2&&Same(data[0],data[2])?7:0;",1,types:"readonly record struct Pair<T>(T First,T Second)where T:unmanaged;",methods:"static bool Same<T>(T a,T b)where T:unmanaged,IEquatable<T> =>a.Equals(b);");
        yield return Case("late_concrete_record","return Same(Make(7),Make(7))?7:0;",types:"readonly record struct Box<T>(T Value);",methods:"static Box<T> Make<T>(T value)=>new(value);static bool Same<T>(T a,T b)where T:unmanaged,IEquatable<T> =>a.Equals(b);");
        yield return Case("nested","Span<Outer> data=stackalloc Outer[]{new(new(7)),new(new(1))};return data.IndexOf(new Outer(new Inner(1)))==1?7:0;",types:"readonly record struct Outer(Inner Value);readonly record struct Inner(int Key);");
        yield return Case("nullable_field","Row[] owner={new(null),new(7),new(null)};ReadOnlySpan<Row> data=owner;return data.IndexOf(new Row(null))==0&&data.LastIndexOf(new Row(null))==2&&data.SequenceEqual(data)?7:0;",1,types:"readonly record struct Row(int? Key);");
        yield return Case("nan_zero","ReadOnlySpan<Row> data=[new(double.NaN,-0.0),new(1,2),new(-double.NaN,0.0)];return data.IndexOf(new Row(double.NaN,0.0))==0&&data.LastIndexOf(new Row(double.NaN,-0.0))==2?7:0;",types:"readonly record struct Row(double First,double Second);");
        yield return Case("enum","ReadOnlySpan<Row> data=[new(E.Low),new(E.High)];return data.IndexOf(new Row((E)(-7)))==0&&data.LastIndexOf(new Row(E.High))==1?7:0;",types:"enum E:sbyte{Low=-7,High=7}readonly record struct Row(E Key);");
        yield return Case("zero_size","Span<Row> data=stackalloc Row[3];return data.IndexOf(default(Row))==0&&data.LastIndexOf(default(Row))==2&&Same(default(Row),default(Row))?7:0;",types:"readonly record struct Row;",methods:"static bool Same<T>(T a,T b)where T:unmanaged,IEquatable<T> =>a.Equals(b);");
        yield return Case("explicit_self_interface","ReadOnlySpan<Row> data=[new(7)];return data.IndexOf(new Row(7))==0?7:0;",types:"readonly record struct Row(int Key):IEquatable<Row>;");
        yield return Case("inherited_self_interface","ReadOnlySpan<Row> data=[new(7)];return data.IndexOf(new Row(7))==0?7:0;",types:"interface IEq<T>:IEquatable<T>{}readonly record struct Row(int Key):IEq<Row>;");
        yield return Case("other_interface","ReadOnlySpan<Row> data=[new(7)];Row value=new(7);return data.IndexOf(value)==0&&Read(value)==7?7:0;",types:"interface IKey{int Read();}readonly record struct Row(int Key):IKey{public int Read()=>Key;}",methods:"static int Read<T>(T value)where T:unmanaged,IKey=>value.Read();");
        yield return Case("overload","ReadOnlySpan<Row> data=[new(7)];Row value=new(7);return data.IndexOf(value)==0&&value.Equals(1)&&Same(value,new Row(7))?7:0;",types:"readonly record struct Row(int Key){public bool Equals(int other)=>other==1;}",methods:"static bool Same<T>(T a,T b)where T:unmanaged,IEquatable<T> =>a.Equals(b);");
        yield return Case("no_system_import","Row[] data={new(7)};return System.Array.IndexOf(data,new Row(7))==0?7:0;",1,imports:"");
        yield return Case("unrelated_name","ReadOnlySpan<Row> data=[new(7)];return data.IndexOf(new Row(7))==0?7:0;",types:"namespace Other{interface IEquatable<T>{bool Different(T other);}}readonly record struct Row(int Key);");
        yield return Case("wide","Row[] data={new(1,2,3,4,5),new(7,8,9,10,11)};return Array.IndexOf(data,new Row(7,8,9,10,11))==1&&Array.LastIndexOf(data,new Row(1,2,3,4,5))==0?7:0;",1,types:"readonly record struct Row(long A,long B,long C,long D,long E);");
    }

    [Theory] [MemberData(nameof(Values))]
    public void Automatic_contracts_match_common_csharp_results(string name,string source,int allocations)
    {
        Assert.Equal(7,CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,$"{name}: {string.Join("\n",compilation.Diagnostics)}");
        var result=compilation.InterpretWithResources();
        Assert.Equal(7,result.ExitCode);
        Assert.Equal(allocations,result.AllocationCount);
        Assert.Equal(allocations,result.DropCount);
        Assert.Equal(0,result.ReallocationCount);
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Theory] [InlineData(false)] [InlineData(true)]
    public void Partial_records_get_one_nominal_contract_in_either_source_order(bool reverse)
    {
        string[] sources=["readonly partial record struct Row(int Key);","readonly partial record struct Row{public int Read()=>Key;}static class Program{static int Main(){Row[] data={new(7)};return System.Array.IndexOf(data,new Row(7))==0?7:0;}}"];
        if(reverse)Array.Reverse(sources);
        Assert.Equal(7,CSharpDifferentialTests.ExecuteCSharp(sources[0],additionalSources:[sources[1]]));
        var compilation=Compilation.Create(sources.Select((source,index)=>new SourceFile($"part{index}.sp",source)).ToArray());
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var record=Assert.Single(compilation.Hir!.Types,type=>type.IsReadOnlyRecord);
        var contract=Assert.Single(record.Interfaces);
        Assert.Equal("System.IEquatable<Row>",contract.FullName);
        Assert.Same(record,Assert.Single(contract.TypeArguments));
        Assert.Equal(7,compilation.Interpret());
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("readonly record struct Row(string Value);","Row[] data=Array.Empty<Row>();return Array.IndexOf(data,new Row(\"x\"));","")]
    [InlineData("class Leaf{public int Key;}readonly record struct Row(Leaf Value);","Row[] data=Array.Empty<Row>();return Array.IndexOf(data,new Row(new Leaf()));","")]
    [InlineData("struct Row{public int Key;public readonly bool Equals(Row other)=>true;}","return Same(default(Row),default(Row))?7:0;","static bool Same<T>(T a,T b)where T:unmanaged,IEquatable<T> =>a.Equals(b);")]
    [InlineData("readonly record struct Box<T>(T Value)where T:unmanaged;","return 0;","static bool Same<T>(Box<T> a,Box<T> b)where T:unmanaged=>a.Equals(b);")]
    [InlineData("namespace Other{interface IEquatable<T>{bool Equals(T other);}}readonly record struct Row(int Key);","return Same(new Row(7),new Row(7))?7:0;","static bool Same<T>(T a,T b)where T:unmanaged,Other.IEquatable<T> =>a.Equals(b);")]
    public void Owning_values_and_unproven_contracts_remain_rejected(string types,string body,string methods)
    {
        Assert.False(FrontendTests.Compile(Source(body,types,methods)).Success);
    }

    [Fact]
    public void A_later_owned_field_does_not_make_an_unused_record_implement_a_value_contract()
    {
        var compilation=FrontendTests.Compile(Source("Row row=new(new Holder{Items=new int[]{7}});return row.Value.Items[0];","readonly record struct Row(Holder Value);struct Holder{public int[] Items;}"));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Empty(Assert.Single(compilation.Hir!.Types,type=>type.IsReadOnlyRecord).Interfaces);
        var result=compilation.InterpretWithResources();
        Assert.Equal(7,result.ExitCode);
        Assert.Equal(1,result.AllocationCount);
        Assert.Equal(1,result.DropCount);
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [WindowsTheory] [InlineData(true)]
    public async Task Native_short_record_contract_combination(bool optimize)
    {
        var source=Source("""
            Row[] data={new(7),new(1),new(7)};
            if(Array.IndexOf(data,new Row(7),1)!=2||Array.LastIndexOf(data,new Row(7),1)!=0)return 1;
            Span<Row> view=stackalloc Row[]{new(7),new(1)};if(view.IndexOf(new Row(1))!=1||!view.SequenceEqual(view))return 2;
            List<Row> list=new(2){new(7),new(1)};if(!list.Remove(new Row(7))||list[0].Key!=1)return 3;
            Box<int> a=Make(7),b=Make(7);if(!Same(a,b))return 4;
            ReadOnlySpan<Floating> floating=[new(double.NaN,-0.0),new(1,2),new(-double.NaN,0.0)];
            return floating.IndexOf(new Floating(double.NaN,0.0))==0&&floating.LastIndexOf(new Floating(double.NaN,-0.0))==2?7:5;
            ""","readonly record struct Row(int Key);readonly record struct Box<T>(T Value);readonly record struct Floating(double First,double Second);",
            "static Box<T> Make<T>(T value)=>new(value);static bool Same<T>(T a,T b)where T:unmanaged,IEquatable<T> =>a.Equals(b);");
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,"records.exe"),optimize:optimize);
        Assert.Equal(7,(await ProcessRunner.RunAsync(build.ExecutablePath,[],timeout:TimeSpan.FromSeconds(10))).ExitCode);
    }
}

using System.Reflection;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ArraySortTests
{
    private const string Row = "struct Row:IComparable<Row>{public int Key,Tag;public readonly int CompareTo(Row other)=>Key<other.Key?-1:Key>other.Key?1:0;}";
    private const string Desc = "static int Desc(int x,int y)=>x<y?1:x>y?-1:0;";
    private static string Source(string body, string methods = "", string types = "", string imports = "using System;") =>
        imports + types + "static class Program{static int Main(){" + body + "}" + methods + "}";
    private static object[] Case(string name, string body, int allocations = 1, string methods = "", string types = "", string imports = "using System;") =>
        [name, Source(body, methods, types, imports), allocations];

    public static IEnumerable<object[]> Values()
    {
        foreach (var type in new[] { "byte", "sbyte", "short", "ushort", "char", "int", "uint", "long", "ulong", "nint", "nuint", "float", "double" })
            yield return Case(type, $$"""{{type}}[] values={({{type}})7,({{type}})1,({{type}})3};Array.Sort(values);return values[0]==1&&values[1]==3&&values[2]==7?7:0;""");
        yield return Case("bool", "bool[] values={true,false,true,false};Array.Sort(values);return !values[0]&&!values[1]&&values[2]&&values[3]?7:0;");
        yield return Case("range", "int[] values={99,7,1,3,88};Array.Sort(values,1,3);return values[0]==99&&values[1]==1&&values[2]==3&&values[3]==7&&values[4]==88?7:0;");
        yield return Case("empty", "int[] values=Array.Empty<int>();Array.Sort(values);Array.Sort(values,0,0);return values.Length==0?7:0;", 0);
        yield return Case("end_zero", "int[] values={7};Array.Sort<int>(values,values.Length,0);Array.Sort(values);return values[0];");
        yield return Case("named_snapshot", "int[] values={99,7,1,88};int length=2;Array.Sort(length:length,array:values,index:length=1);return length==1&&values[0]==99&&values[1]==1&&values[2]==7&&values[3]==88?7:0;");
        yield return Case("shared_read", "int[] values={7,1,3};Array.Sort(values,0,Size(in values));return values[0]==1&&values[2]==7?7:0;", methods:"static int Size(in int[] values)=>values.Length;");
        yield return Case("lambda", "int[] values={1,7,3};Array.Sort(values,static(x,y)=>x<y?1:x>y?-1:0);return values[0]==7&&values[2]==1?7:0;");
        yield return Case("method_group", "int[] values={1,7,3};Array.Sort<int>(array:values,comparison:Desc);return values[0]==7&&values[2]==1?7:0;", methods:Desc);
        yield return Case("delegate", "Comparison<int> comparison=Desc;int[] values={1,7};Array.Sort(values,comparison);return values[0];", methods:Desc);
        const string trace = Desc + "static ref int[] Once(ref int[] values,ref int trace){trace=trace*10+2;return ref values;}static int Arg(ref int trace,int digit,int value){trace=trace*10+digit;return value;}static Comparison<int> Choose(ref int trace){trace=trace*10+1;return Desc;}";
        yield return Case("array_middle", "int[] values={7,1};int trace=0;Array.Sort(length:Arg(ref trace,1,2),array:Once(ref values,ref trace),index:Arg(ref trace,3,0));return trace==123&&values[0]==1?7:0;", methods:trace);
        yield return Case("array_last", "int[] values={7,1};int trace=0;Array.Sort(index:Arg(ref trace,3,0),length:Arg(ref trace,4,2),array:Once(ref values,ref trace));return trace==342&&values[0]==1?7:0;", methods:trace);
        yield return Case("comparison_first", "int[] values={1,7};int trace=0;Array.Sort(comparison:Choose(ref trace),array:Once(ref values,ref trace));return trace==12&&values[0]==7?7:0;", methods:trace);
        yield return Case("comparison_last", "int[] values={1,7};int trace=0;Array.Sort(Once(ref values,ref trace),Choose(ref trace));return trace==21&&values[0]==7?7:0;", methods:trace);
        yield return Case("change_before_borrow", "int[] values={1,2};Array.Sort(index:Change(ref values),length:2,array:values);return values[0]==2&&values[1]==7?7:0;", methods:"static int Change(ref int[] values){values[0]=7;return 0;}");
        yield return Case("comparison_factory_empty", "int calls=0;int[] values=Array.Empty<int>();Array.Sort(values,Make(ref calls));return calls==1?7:0;", 0, "static Comparison<int> Make(ref int calls){calls++;return static(x,y)=>x/(x-y);}");
        yield return Case("comparison_single", "int[] values={7};Array.Sort(values,static(x,y)=>x/(x-y));return values[0];");
        yield return Case("comparable", "Row[] values={new(){Key=7,Tag=70},new(){Key=1,Tag=10},new(){Key=3,Tag=30}};Array.Sort(values);return values[0].Tag==10&&values[1].Tag==30&&values[2].Tag==70?7:0;", types:Row);
        yield return Case("copy_delegate_field", "Box[] values={new(){Key=7,Get=static()=>1},new(){Key=1,Get=static()=>7}};Array.Sort(values,static(x,y)=>x.Key-y.Key);return values[0].Get();", types:"struct Box{public int Key;public Func<int> Get;}");
        yield return Case("zero_size", "Unit[] values=new Unit[17];Array.Sort(values);Array.Sort(values,3,14);return values.Length==17?7:0;", 0, types:"struct Unit:IComparable<Unit>{public readonly int CompareTo(Unit other)=>0;}");
        yield return Case("generic_scalar", "int[] values={7,1};Order(ref values);return values[0]==1?7:0;", methods:"static void Order<T>(ref T[] values)where T:unmanaged{Array.Sort(values);Array.Sort<T>(length:0,array:values,index:values.Length);}");
        yield return Case("generic_comparable", "Row[] values={new(){Key=7},new(){Key=1}};Order(ref values);return values[0].Key==1?7:0;", methods:"static void Order<T>(ref T[] values)where T:unmanaged,IComparable<T>{Array.Sort(values);}", types:Row);
        yield return Case("generic_comparison", "int[] values={1,7};Order(ref values,Desc);return values[0];", methods:Desc+"static void Order<T>(ref T[] values,Comparison<T> comparison)where T:unmanaged{Array.Sort(values,comparison);}");
        yield return Case("field", "Holder holder=new(){Values=new int[]{7,1}};Array.Sort(holder.Values);return holder.Values[0]==1?7:0;", 2, types:"class Holder{public int[] Values;}");
        yield return Case("temporary", "Array.Sort(new int[]{7,1});return 7;");
        yield return Case("move_after", "int[] values={7,1};Array.Sort(values);int[] moved=values;return moved[0]==1?7:0;");
        yield return Case("type_alias", "int[] values={7,1};A.Sort(values);return values[0]==1?7:0;", imports:"using A=System.Array;");
        yield return Case("static_import", "int[] values={7,1};Sort(values);return values[0]==1?7:0;", imports:"using static System.Array;");
        yield return Case("source_shadow", "int[] values={1};return Array.Sort(values);", types:"static class Array{public static int Sort<T>(T[] values)=>7;}");
        yield return Case("floating_bits", "float nan=BitConverter.Int32BitsToSingle(2143289635);float[] values={7.0f,-0.0f,nan,0.0f,float.NegativeInfinity};Array.Sort(values);int a=BitConverter.SingleToInt32Bits(values[2]),b=BitConverter.SingleToInt32Bits(values[3]);return BitConverter.SingleToInt32Bits(values[0])==2143289635&&values[1]==float.NegativeInfinity&&values[4]==7.0f&&(a==0&&b==int.MinValue||b==0&&a==int.MinValue)?7:0;");
        yield return Case("collection_out", "int calls=0;Array.Sort<int>([Next(out int first,ref calls),Next(out int second,ref calls)]);return calls==2&&first==1&&second==2?7:0;", methods:"static int Next(out int value,ref int calls){calls++;value=calls;return value;}");
    }

    [Theory] [MemberData(nameof(Values))]
    public void Sorting_matches_csharp_without_sort_allocations(string name, string source, int allocations)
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

    [Theory]
    [InlineData("int[] moved=values;Array.Sort(values);", "", "", "OWN2001")]
    [InlineData("ref readonly int[] read=ref values;Array.Sort(read);", "", "", "SHP3006")]
    [InlineData("", "static void Bad(in int[] data){Array.Sort(data,0,0);}", "", "SHP3006")]
    [InlineData("ref int first=ref values[0];Array.Sort(values);first=3;", "", "", "OWN2002")]
    [InlineData("ReadOnlySpan<int> view=values;Array.Sort(values,0,0);int read=view[0];", "", "", "OWN2002")]
    [InlineData("Array.Sort(values,Change(ref values),1);", "static int Change(ref int[] data){data[0]=1;return 0;}", "", "OWN2002")]
    [InlineData("Array.Sort(values,Choose(ref values));", "static Comparison<int> Choose(ref int[] data){data[0]=1;return static(x,y)=>0;}", "", "OWN2002")]
    [InlineData("Array.Sort(values,0,Consume(values));", "static int Consume(int[] data)=>data.Length;", "", "OWN2002")]
    [InlineData("Leaf[] owned=Array.Empty<Leaf>();Array.Sort(owned,static(x,y)=>0);", "", "class Leaf{public int Key;}", "SHP3057")]
    [InlineData("Box[] data=new Box[0];Array.Sort(data);", "", "struct Box{public int Key;}", "SHP3045")]
    [InlineData("", "static void Bad<T>(ref T[] data){Array.Sort(data);}", "", "SHP3057")]
    public void Invalid_element_or_borrow_contracts_are_rejected(string body, string methods, string types, string code)
    {
        var compilation = FrontendTests.Compile(Source("int[] values={7};"+body+"return 0;", methods, types));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
    }

    [Theory]
    [InlineData("Array.Sort(values,index:0,count:1);")]
    [InlineData("Array.Sort(values,0);")]
    [InlineData("Array.Sort(ref values);")]
    [InlineData("Array.Sort(values,static(int x)=>0);")]
    [InlineData("Func<int,int,int> compare=static(x,y)=>0;Array.Sort(values,compare);")]
    public void Unknown_overloads_and_argument_shapes_are_rejected(string body) => Assert.False(FrontendTests.Compile(Source("int[] values={7};"+body+"return 0;")).Success);

    [Theory]
    [InlineData("Action<int[]> sort=Array.Sort<int>;")]
    [InlineData("Action<int[],int,int> sort=Array.Sort;")]
    [InlineData("Action<int[],Comparison<int>> sort=Array.Sort<int>;")]
    public void Array_sort_method_groups_cannot_lose_the_borrow_contract(string body)
    {
        var compilation = FrontendTests.Compile(Source(body+"return 0;"));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == "SHP3058");
    }

    [Theory]
    [InlineData(-1,0,3)] [InlineData(0,-1,3)] [InlineData(4,0,3)]
    [InlineData(3,1,3)] [InlineData(1,int.MaxValue,3)] [InlineData(1,0,0)]
    public void Invalid_ranges_panic(int index, int length, int size)
    {
        var source = Source($"int[] values=new int[{size}];Array.Sort(values,{index},{length});return 0;");
        var error = Assert.ThrowsAny<Exception>(() => CSharpDifferentialTests.ExecuteCSharp(source));
        Assert.IsAssignableFrom<ArgumentException>((error as TargetInvocationException)?.InnerException ?? error);
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Contains("范围越界", Assert.Throws<SharpestPanicException>(() => compilation.Interpret()).Message);
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Fact]
    public void Argument_failure_precedes_range_validation()
    {
        var compilation = FrontendTests.Compile(Source("int[] values={7};Array.Sort(values,-1,Divide(0));return 0;", "static int Divide(int value)=>1/value;"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Contains("除数为零", Assert.Throws<SharpestPanicException>(() => compilation.Interpret()).Message);
    }

    [Fact]
    public void A_user_source_path_cannot_gain_the_trusted_facade_template_contract()
    {
        var source = "namespace System{static class Array{public static void Sort<T>(T[] data){Span<T> view=data;view.Sort();}}}static class Program{static int Main()=>7;}";
        var compilation = Compilation.Create([new SourceFile("<sharpest-runtime>/Array.sp", source)]);
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == "SHP3045");
    }

    [Fact]
    public void Mutable_comparable_uses_element_snapshots()
    {
        var source = Source("Row[] values={new(){Key=7,Tag=70},new(){Key=1,Tag=10}};Array.Sort(values);return values[0].Key==1&&values[0].Tag==10&&values[1].Tag==70?7:0;",
            types:"struct Row:IComparable<Row>{public int Key,Tag;public int CompareTo(Row other){Tag=999;other.Tag=888;return Key<other.Key?-1:Key>other.Key?1:0;}}");
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(1, result.AllocationCount);
        Assert.Equal(1, result.DropCount);
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("global using A=System.Array;", "A.Sort(values)")]
    [InlineData("global using static System.Array;", "Sort(values)")]
    public void Global_imports_resolve_across_source_files(string imports, string call)
    {
        var compilation = Compilation.Create([new SourceFile("imports.sp",imports),
            new SourceFile("main.sp","static class Program{static int Main(){int[] values={7,1,3};"+call+";return values[0]==1&&values[1]==3&&values[2]==7?7:0;}}")]);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(7, compilation.Interpret());
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Native_short_combination_or_invalid_range(bool invalid)
    {
        var body = invalid ? "int[] data={7};Array.Sort(data,1,int.MaxValue);return 1;" : """
            for(int n=0;n<=33;n++){
                int[] data=new int[n];for(int i=0;i<n;i++)data[i]=(n-i)%5;
                Array.Sort(data);for(int i=1;i<n;i++)if(data[i-1]>data[i])return 1;
                Array.Sort(data,static(x,y)=>x<y?1:x>y?-1:0);for(int i=1;i<n;i++)if(data[i-1]<data[i])return 2;
            }
            int[] values={99,7,1,3,88};int length=3;
            Array.Sort(length:length,index:length=1,array:values);
            if(length!=1||values[0]!=99||values[1]!=1||values[2]!=3||values[3]!=7||values[4]!=88)return 3;
            Row[] rows={new(){Key=7,Tag=70},new(){Key=1,Tag=10}};Order(ref rows);
            Unit[] zero=new Unit[17];Array.Sort(zero);Array.Sort(zero,17,0);
            return rows[0].Tag==10&&rows[1].Tag==70?7:4;
            """;
        var compilation = FrontendTests.Compile(Source(body,"static void Order<T>(ref T[] data)where T:unmanaged,IComparable<T>{Array.Sort(data);}",Row+"struct Unit:IComparable<Unit>{public readonly int CompareTo(Unit other)=>0;}"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,"sort.exe"),optimize:true);
        Assert.Equal(invalid?70:7,(await ProcessRunner.RunAsync(build.ExecutablePath,[],timeout:TimeSpan.FromSeconds(10))).ExitCode);
    }
}

using System.Reflection;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ListReverseTests
{
    private static string Source(string body, string methods = "", string types = "") =>
        "using System;using System.Collections.Generic;class Leaf{public int Value;}struct Owned{public Leaf Item;public int Code;}struct Empty{}" +
        types + "static class Program{static int Main(){" + body + "}" + methods + "}";
    private static object[] Case(string name, string body, int allocations = 1, string methods = "", string types = "") =>
        [name, Source(body, methods, types), allocations];

    public static IEnumerable<object[]> Values()
    {
        foreach (var type in new[] { "int", "sbyte", "byte", "short", "ushort", "char" })
            yield return Case(type, $$"""List<{{type}}> values=new(8){({{type}})1,({{type}})2,({{type}})7};values.Reverse();return values.Count==3&&values.Capacity==8&&values[0]==7&&values[1]==2&&values[2]==1?7:0;""");
        yield return Case("empty", "List<Leaf> values=new();values.Reverse();values.Reverse(0,0);return values.Count==0&&values.Capacity==0?7:0;", 0);
        yield return Case("reserved_empty", "List<Leaf> values=new(8);values.Reverse();values.Reverse(count:0,index:0);return values.Count==0&&values.Capacity==8?7:0;");
        yield return Case("singleton", "List<Leaf> values=new(8){new(){Value=7}};values.Reverse();return values[0].Value;", 2);
        yield return Case("odd_owned", "List<Leaf> values=new(8){new(){Value=1},new(){Value=2},new(){Value=7}};values.Reverse();return values.Count==3&&values.Capacity==8&&values[0].Value==7&&values[1].Value==2&&values[2].Value==1?7:0;", 4);
        yield return Case("even_slice", "List<int> values=new(9){1,2,3,7,9,11};values.Reverse(1,count:4);return values[0]==1&&values[1]==9&&values[2]==7&&values[3]==3&&values[4]==2&&values[5]==11?7:0;");
        yield return Case("prefix", "List<int> values=new(){1,2,7,9};values.Reverse(index:0,3);return values[0]==7&&values[1]==2&&values[2]==1&&values[3]==9?7:0;");
        yield return Case("suffix", "List<int> values=new(){1,2,7};values.Reverse(count:2,index:1);return values[0]==1&&values[1]==7&&values[2]==2?7:0;");
        yield return Case("zero_end", "List<int> values=new(8){1,7};values.Reverse(values.Count,0);values.Reverse(1,1);return values[0]==1&&values[1]==7&&values.Capacity==8?7:0;");
        yield return Case("cleared_prefix", "List<Leaf> values=new(8){new(){Value=7}};values.Clear();values.Reverse();return values.Count==0&&values.Capacity==8?7:0;", 2);
        yield return Case("removed_prefix", "List<Leaf> values=new(8){new(){Value=1},new(){Value=7},new(){Value=9}};values.RemoveAt(2);values.Reverse();values.Add(new(){Value=11});return values.Count==3&&values[0].Value==7&&values[1].Value==1&&values[2].Value==11?7:0;", 5);
        yield return Case("owning_struct", "List<Owned> values=new(8){new(){Item=new(){Value=1},Code=10},new(){Item=new(){Value=7},Code=70}};values.Reverse();return values[0].Item.Value==7&&values[0].Code==70&&values[1].Item.Value==1&&values[1].Code==10?7:0;", 3);
        yield return Case("owning_arrays", "List<int[]> values=new(8){new int[]{1},new int[]{7,9}};values.Reverse();return values[0].Length==2&&values[0][0]==7&&values[1][0]==1?7:0;", 3);
        yield return Case("owning_strings", "List<string> values=new(8){$\"{1}\",$\"{2}\",$\"{7}\"};values.Reverse();return values[0]==\"7\"&&values[1]==\"2\"&&values[2]==\"1\"?7:0;", 4);
        yield return Case("nullable_owner", "List<Owned?> values=new(){new Owned{Item=new(){Value=7},Code=3},null,null};values.Reverse();return !values[0].HasValue&&!values[1].HasValue&&values[2].HasValue?7:0;", 2);
        yield return Case("bool", "List<bool> values=new(){true,false,false};values.Reverse();return !values[0]&&!values[1]&&values[2]?7:0;");
        yield return Case("tuple", "List<(int id,bool active)> values=new(){(1,false),(7,true)};values.Reverse();return values[0].id==7&&values[0].active&&values[1].id==1?7:0;");
        yield return Case("delegate", "Func<int> one=static()=>1;Func<int> seven=static()=>7;List<Func<int>> values=new(){one,seven};values.Reverse();return values[0]();");
        yield return Case("zero_size", "List<Empty> values=new(8){new(),new(),new()};values.Reverse();values.Reverse(1,2);return values.Count==3&&values.Capacity==8?7:0;", 0);
        const string generic = "static void Flip<T>(ref List<T> values,int start,int count){values.Reverse(count:count,index:start);}";
        yield return Case("generic_owned", "List<Leaf> values=new(){new(){Value=1},new(){Value=7}};Flip(ref values,0,values.Count);return values[0].Value;", 3, generic);
        yield return Case("generic_copy", "List<int> values=new(){1,7};Flip(ref values,0,2);return values[0];", 1, generic);
        yield return Case("generic_whole", "List<Leaf> values=new(){new(){Value=1},new(){Value=7}};Flip(ref values);return values[0].Value;", 3, "static void Flip<T>(ref List<T> values){values.Reverse();}");
        yield return Case("shared_argument", "List<int> values=new(){1,7};values.Reverse(0,Size(in values));return values[0];", methods: "static int Size(in List<int> values)=>values.Count;");
        yield return Case("snapshot", "List<int> values=new(){1,2,7};int index=1;values.Reverse(index,index=2);return index==2&&values[0]==1&&values[1]==7&&values[2]==2?7:0;");
        yield return Case("named_snapshot", "List<int> values=new(){1,2,7};int count=2;values.Reverse(count:count,index:count=1);return count==1&&values[0]==1&&values[1]==7&&values[2]==2?7:0;");
        const string trace = "static ref List<int> Once(ref List<int> values,ref int trace){trace=trace*10+1;return ref values;}static int Arg(ref int trace,int digit,int value){trace=trace*10+digit;return value;}";
        yield return Case("receiver_and_arguments_once", "List<int> values=new(){1,7};int trace=0;Once(ref values,ref trace).Reverse(Arg(ref trace,2,0),Arg(ref trace,3,2));return trace==123&&values[0]==7?7:0;", methods: trace);
        yield return Case("named_evaluation_order", "List<int> values=new(){1,7};int trace=0;Once(ref values,ref trace).Reverse(count:Arg(ref trace,2,2),index:Arg(ref trace,3,0));return trace==123&&values[0]==7?7:0;", methods: trace);
        yield return Case("whole_receiver_once", "List<int> values=new(){1,7};int trace=0;Once(ref values,ref trace).Reverse();return trace==1&&values[0]==7?7:0;", methods: trace);
        yield return Case("small_range_arguments", "List<int> values=new(){1,2,7};sbyte start=1;ushort count=2;values.Reverse(start,count);return values[1];");
        yield return Case("field", "Shelf shelf=new(){Values=new(8){new(){Value=1},new(){Value=7}}};shelf.Values.Reverse();return shelf.Values[0].Value;", 4, types: "class Shelf{public List<Leaf> Values;}");
        yield return Case("mutable_alias", "List<Leaf> values=new(){new(){Value=1},new(){Value=7}};ref List<Leaf> alias=ref values;alias.Reverse();return values[0].Value;", 3);
        yield return Case("last_borrow_use", "List<Leaf> values=new(){new(){Value=1},new(){Value=7}};ref readonly int first=ref values[0].Value;int before=first;values.Reverse();return before==1&&values[0].Value==7?7:0;", 3);
        yield return Case("temporary", "Make().Reverse();return 7;", 3, "static List<Leaf> Make()=>new(){new(){Value=1},new(){Value=7}};");
        yield return Case("replace_owned", "List<Leaf> values=new(){new(){Value=1},new(){Value=7}};values.Reverse();values[1]=new(){Value=9};return values[0].Value==7&&values[1].Value==9?7:0;", 4);
        yield return Case("clear_and_refill", "List<Leaf> values=new(8){new(){Value=1},new(){Value=2}};values.Reverse();values.Clear();values.Add(new(){Value=7});return values.Count==1&&values.Capacity==8?values[0].Value:0;", 4);
        yield return Case("move_after", "List<Leaf> values=new(){new(){Value=1},new(){Value=7}};values.Reverse();List<Leaf> moved=values;return moved[0].Value;", 3);
        yield return Case("user_method", "Other value=default;return value.Reverse(count:3,index:4);", 0, types: "struct Other{public int Reverse(int index,int count)=>index+count;}");
        yield return Case("valid_ranges", """
            for(int n=0;n<=6;n++)for(int start=0;start<=n;start++)for(int count=0;count<=n-start;count++){
                List<int> values=new(8);for(int i=0;i<n;i++)values.Add(i);values.Reverse(count:count,index:start);
                if(values.Count!=n||values.Capacity!=8)return 1;
                for(int i=0;i<n;i++){int expected=i>=start&&i<start+count?start+start+count-1-i:i;if(values[i]!=expected)return 2;}
            }return 7;
            """, 84);
    }

    [Theory] [MemberData(nameof(Values))]
    public void Reversal_matches_fixed_csharp_and_preserves_resources(string name, string source, int allocations)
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
    [InlineData("values.Reverse(0);", "", "SHP3015")]
    [InlineData("values.Reverse(0,0,0);", "", "SHP3015")]
    [InlineData("values.Reverse<int>();", "", "SHP3015")]
    [InlineData("values.Reverse(start:0,count:0);", "", "SHP3015")]
    [InlineData("values.Reverse(index:0,index:0);", "", "SHP3015")]
    [InlineData("values.Reverse(count:0,0);", "", "SHP3015")]
    [InlineData("int i=0;values.Reverse(ref i,0);", "", "SHP3015")]
    [InlineData("int i=0;values.Reverse(0,in i);", "", "SHP3015")]
    [InlineData("values.Reverse(true,0);", "", "SHP1004")]
    [InlineData("values.Reverse(0,false);", "", "SHP1004")]
    [InlineData("return values.Reverse();", "", "SHP1004")]
    [InlineData("List<int> moved=values;values.Reverse();", "", "OWN2001")]
    [InlineData("ref readonly List<int> alias=ref values;alias.Reverse();", "", "SHP3006")]
    [InlineData("", "static void Bad(in List<int> values){values.Reverse(0,0);}", "SHP3006")]
    [InlineData("ref int first=ref values[0];values.Reverse();first=3;", "", "OWN2002")]
    [InlineData("ref readonly int first=ref values[0];values.Reverse(0,0);int read=first;", "", "OWN2002")]
    [InlineData("Span<int> view=System.Runtime.InteropServices.CollectionsMarshal.AsSpan(values);values.Reverse();int read=view[0];", "", "OWN2002")]
    [InlineData("values.Reverse(Change(ref values),0);", "static int Change(ref List<int> values){values.Clear();return 0;}", "OWN2002")]
    [InlineData("values.Reverse(0,Consume(values));", "static int Consume(List<int> values)=>values.Count;", "OWN2002")]
    public void Invalid_calls_and_borrow_conflicts_are_rejected(string body, string methods, string code)
    {
        var compilation = FrontendTests.Compile(Source("List<int> values=new(){7};" + body + "return 0;", methods));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Fact]
    public void Uninitialized_receiver_is_rejected()
    {
        var compilation = FrontendTests.Compile(Source("List<int> values;values.Reverse();return 0;"));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == "SHP2001");
    }

    [Theory]
    [InlineData(0, 1, 0)] [InlineData(-1, 0, 3)] [InlineData(0, -1, 3)]
    [InlineData(4, 0, 3)] [InlineData(3, 1, 3)] [InlineData(2, 2, 3)]
    [InlineData(int.MaxValue, 0, 3)] [InlineData(0, int.MaxValue, 3)]
    [InlineData(1, int.MaxValue, 3)] [InlineData(int.MinValue, 0, 3)]
    public void Invalid_ranges_panic_against_count(int index, int count, int size)
    {
        var source = Source($"List<int> values=new(8);for(int i=0;i<{size};i++)values.Add(i);values.Reverse({index},{count});return 0;");
        var error = Assert.ThrowsAny<Exception>(() => CSharpDifferentialTests.ExecuteCSharp(source));
        Assert.IsAssignableFrom<ArgumentException>((error as TargetInvocationException)?.InnerException ?? error);
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Contains("范围越界", Assert.Throws<SharpestPanicException>(() => compilation.Interpret()).Message);
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Fact]
    public void Arguments_execute_before_range_validation()
    {
        var source = Source("List<int> values=new(){7};values.Reverse(-1,Divide(0));return 0;", "static int Divide(int value)=>1/value;");
        var error = Assert.ThrowsAny<Exception>(() => CSharpDifferentialTests.ExecuteCSharp(source));
        Assert.IsType<DivideByZeroException>((error as TargetInvocationException)?.InnerException ?? error);
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Contains("除数为零", Assert.Throws<SharpestPanicException>(() => compilation.Interpret()).Message);
    }

    [Fact]
    public void Reversed_owners_drop_in_their_new_order()
    {
        var compilation = FrontendTests.Compile(Source("List<Leaf> values=new(4){new(){Value=1},new(){Value=2},new(){Value=7}};values.Reverse();return values[0].Value;"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(new[] { "allocate:List<Leaf>#1", "allocate:Leaf#2", "allocate:Leaf#3", "allocate:Leaf#4", "drop:Leaf#4", "drop:Leaf#3", "drop:Leaf#2", "drop:List<Leaf>#1" }, compilation.InterpretWithResources().Events);
    }

    [WindowsTheory] [InlineData(true)]
    public async Task Zero_sized_elements_still_require_a_valid_native_range(bool optimize)
    {
        var compilation = FrontendTests.Compile(Source("List<Empty> values=new(8){new(),new()};values.Reverse(2,1);return 1;"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Contains("范围越界", Assert.Throws<SharpestPanicException>(() => compilation.Interpret()).Message);
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "zero-reverse.exe"), optimize);
        Assert.Equal(70, (await ProcessRunner.RunAsync(build.ExecutablePath, [], timeout: TimeSpan.FromSeconds(10))).ExitCode);
    }

    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Native_reversal_preserves_owners_and_validates_ranges(bool invalid)
    {
        var body = invalid ? "List<Leaf> values=new(8){new(){Value=7}};values.Reverse(1,int.MaxValue);return 1;" : """
            List<Leaf> values=new(40);for(int i=0;i<33;i++)values.Add(new(){Value=i});
            values.Reverse();for(int i=0;i<33;i++)if(values[i].Value!=32-i)return 1;
            Flip(ref values,1,31);for(int i=0;i<33;i++){int expected=i==0?32:i==32?0:i;if(values[i].Value!=expected)return 2;}
            values.Add(new(){Value=7});if(values.Count!=34||values.Capacity!=40||values[33].Value!=7)return 3;
            List<Owned> owned=new(4){new(){Item=new(){Value=1},Code=10},new(){Item=new(){Value=7},Code=70}};
            owned.Reverse();if(owned[0].Item.Value!=7||owned[0].Code!=70||owned[1].Item.Value!=1)return 4;
            List<Empty> zero=new(8){new(),new()};zero.Reverse();zero.Reverse(2,0);if(zero.Count!=2)return 5;
            List<Leaf> empty=new();empty.Reverse();empty.Reverse(0,0);values.Clear();return 7;
            """;
        var source = Source(body, "static void Flip<T>(ref List<T> values,int index,int count){values.Reverse(count:count,index:index);}");
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        if (!invalid) Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "reverse.exe"), optimize: true);
        Assert.Equal(invalid ? 70 : 7, (await ProcessRunner.RunAsync(build.ExecutablePath, [], timeout: TimeSpan.FromSeconds(10))).ExitCode);
    }
}

using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ListInitializerTests
{
    private static string Source(string body, string methods = "") => ListClearTests.Source(body, methods);
    private static object[] Case(string name, string body, int expected, int allocations, int resizes = 0, string methods = "") =>
        [name, Source(body, methods), expected, allocations, resizes];

    public static IEnumerable<object[]> Values()
    {
        yield return Case("empty", "List<int> a=new List<int>{}; return a.Count+a.Capacity;", 0, 0);
        yield return Case("target_typed", "List<int> a=new(){1,2,3}; return a.Count*10+a.Capacity+a[0]+a[2];", 38, 1);
        yield return Case("grow_reserved", "List<int> a=new(2){1,2,3}; return a.Count*10+a.Capacity;", 34, 1, 1);
        yield return Case("evaluation_order", "int trace=0; List<int> a=new(Arg(ref trace,1,1)){Arg(ref trace,2,7),Arg(ref trace,3,11)}; return trace+a[0]+a[1];", 141, 1, 1,
            "static int Arg(ref int trace,int digit,int value){trace=trace*10+digit;return value;}");
        yield return Case("snapshot", "int n=1; List<int> a=new(){n,(n=7),n++}; return a[0]*100+a[1]*10+a[2]+n;", 185, 1);
        yield return Case("owned_move", "Leaf first=Make(3); List<Leaf> a=new(){first,Make(7)}; return Sum(in a);", 10, 3);
        yield return Case("owned_struct", "List<Entry> a=new(1){MakeEntry(1),MakeEntry(7)}; return a[0].Left.Value+a[1].Right.Value;", 9, 5, 1);
        yield return Case("copy_struct", "List<Point> a=new(){new(){X=3,Y=5},new Point{X=7,Y=11}}; return a[0].Y+a[1].X;", 12, 1);
        yield return Case("generic_owned", "List<Leaf> a=Pack(Make(3),Make(7)); return Sum(in a);", 10, 3, methods:
            "static List<T> Pack<T>(T first,T second)=>new(){first,second};");
        yield return Case("generic_copy", "List<int> a=Pack(3,7); return a[0]+a[1];", 10, 1, methods:
            "static List<T> Pack<T>(T first,T second)=>new(){first,second};");
        yield return Case("object_field", "Shelf value=new(){Values=new(){Make(3),Make(7)}}; return Sum(in value.Values);", 10, 4);
        yield return Case("loop_reentry", "int sum=0; for(int i=0;i<2;i++){List<int> a=new(){i};sum+=a[0];} return sum;", 1, 2);
        yield return Case("into_array", "List<Leaf> a=new(2){Make(3),Make(7)}; Leaf[] b=a.IntoArray(); return b[0].Value+b[1].Value;", 10, 3);
        yield return Case("complex_single", "List<int> a=new List<int>{{3},{7}}; return a[0]+a[1];", 10, 1);
        yield return Case("discard_temporary", "new List<Leaf>{Make(3),Make(7)}; return 0;", 0, 3);
        yield return Case("borrow_temporary", "return Read(new List<Leaf>{Make(7)}[0]);", 7, 2);
        yield return Case("output_scope", "List<int> a=new(){Seed(out var n),n}; return a[0]+a[1]+n;", 21, 1, methods:
            "static int Seed(out int value){value=7;return value;}");
        yield return Case("byte", "List<byte> a=new(){1,255}; return a[0]+a[1];", 256, 1);
        yield return Case("char", "List<char> a=new(){'A',(char)65535}; return a[0]+a[1];", 65600, 1);
        yield return Case("bool", "List<bool> a=new(){true,false}; return a[0]&&!a[1]?7:0;", 7, 1);
        yield return Case("dynamic_string", "string left=\"x\",right=\"y\"; List<string> a=new(){left+right,right+left}; return a[0]==\"xy\"&&a[1]==\"yx\"?7:0;", 7, 3);
        yield return Case("skipped_branch", "bool choose=false; List<Leaf> a=choose?new(){Make(1),Fail()}:new(){Make(7)}; return Sum(in a);", 7, 2, methods:
            "static Leaf Fail(){int zero=0;return Make(1/zero);}");
        yield return ["zero_sized", Source("List<Empty> a=new(){new(),new(),new(),new(),new()}; return a.Count+a.Capacity;")
            .Replace("public class Leaf", "public struct Empty{} public class Leaf"), 13, 0, 0];
        yield return ["member_initializer", Source("Bucket value=new(); return value.Values[0]+value.Values[1];")
            .Replace("public class Leaf", "class Bucket{public List<int> Values=new(){3,7};} public class Leaf"), 10, 2, 0];
    }

    [Theory]
    [MemberData(nameof(Values))]
    public void Initialization_matches_csharp_and_transfers_each_owner_once(string name, string source, int expected, int allocations, int resizes)
    {
        _ = name;
        Assert.Equal(expected, CSharpDifferentialTests.ExecuteCSharp(source, IntoArrayCases.CSharpAdapter));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(expected, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
        Assert.Equal(resizes, result.ReallocationCount);
    }

    [Theory]
    [InlineData("List<int> a=new(){true}; return 0;", "SHP1004")]
    [InlineData("Leaf value=Make(1); List<Leaf> a=new(){value,value}; return 0;", "OWN2001")]
    [InlineData("Leaf value=Make(1); List<Leaf> a=new(){value}; return value.Value;", "OWN2001")]
    [InlineData("Leaf value=Make(1); ref Leaf alias=ref value; List<Leaf> a=new(){value}; return alias.Value;", "OWN2002")]
    [InlineData("List<int> a=new(){Capacity=3}; return 0;", "SHP3015")]
    [InlineData("List<int> a=new List<int>{{1,2}}; return 0;", "SHP3015")]
    [InlineData("int value; List<int> a=new(){value}; return 0;", "SHP2001")]
    [InlineData("List<Leaf> a=new(){default}; return 0;", "SHP3005")]
    public void Invalid_initializers_and_conflicting_ownership_are_rejected(string body, string code)
    {
        var compilation = FrontendTests.Compile(Source(body));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == code);
    }

    [Fact]
    public void Unused_generic_initializers_and_borrowed_calls_keep_safety_checks()
    {
        var generic = FrontendTests.Compile(Source("return 0;", "static List<T> Bad<T>(T value)=>new(){value,value};"));
        Assert.Contains(generic.Diagnostics, d => d.Code == "OWN2001");
        var borrowed = FrontendTests.Compile(Source("List<int> a=new(){Select(Make(7)).Value}; return a[0];",
            "static ref readonly Leaf Select(in Leaf value)=>ref value;"));
        Assert.Contains(borrowed.Diagnostics, d => d.Code == "SHP3010");
    }

    [Fact]
    public void Constructor_allocation_precedes_items_and_drop_follows_element_order()
    {
        var compilation = FrontendTests.Compile(Source("List<Leaf> a=new(2){Make(3),Make(7)}; return 0;"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(["allocate:List<Leaf>#1", "allocate:Leaf#2", "allocate:Leaf#3",
            "drop:Leaf#2", "drop:Leaf#3", "drop:List<Leaf>#1"], result.Events);
    }

    public static IEnumerable<object[]> NativeValues() => Values()
        .Where(row => (string)row[0] is "evaluation_order" or "owned_struct" or "generic_owned" or "skipped_branch")
        .SelectMany(row => new[] { row.Append(false).ToArray(), row.Append(true).ToArray() });

    [WindowsTheory]
    [MemberData(nameof(NativeValues))]
    public async Task Native_initializers_match_reference(string name, string source, int expected, int allocations, int resizes, bool optimize)
    {
        _ = allocations; _ = resizes;
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name+".exe"), optimize);
        Assert.Equal(expected, (await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(10))).ExitCode);
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Negative_capacity_panics_before_initializer_evaluation(bool optimize)
    {
        var compilation = FrontendTests.Compile(Source("List<int> a=new(-1){Element()}; return a.Count;",
            "static int Element(){int zero=0;return 1/zero;}"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Contains("容量", Assert.Throws<SharpestPanicException>(() => compilation.Interpret()).Message);
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "panic.exe"), optimize);
        Assert.Equal(70, (await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(10))).ExitCode);
    }
}

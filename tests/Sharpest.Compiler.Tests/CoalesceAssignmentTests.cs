using Microsoft.CodeAnalysis.CSharp.Syntax;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class CoalesceAssignmentTests
{
    private static string Source(string body, string helpers = "") => NullableCases.Source(body, """
        static int LeafValue(in Leaf value)=>value.Value;
        static int LeafAndNext(in Leaf value,int next)=>value.Value+next;
        static int SetNumber(ref int? value){value=3;return 7;}
        static ref int? NumberSlot(ref Holder holder,ref int count){count++;return ref holder.Value;}
        static T Fill<T>(ref T? value,T fallback) where T:unmanaged=>value??=fallback;
        static Leaf ReplaceLeaf(ref Leaf? value){value=new Leaf{Value=3};return new Leaf{Value=7};}
        static ReadOnlySpan<int> FillArray(ref int[]? value)=>(value??=new int[]{7});
        """ + helpers);

    public static IEnumerable<object[]> Values()
    {
        yield return ["missing", "int? x=null;int y=x??=7;return y+x.Value;", 14, 0];
        yield return ["present_lazy", "int? x=7;int count=0;int y=x??=Next(ref count);return y+count;", 7, 0];
        yield return ["missing_once", "int? x=null;int count=6;int y=x??=Next(ref count);return y+x.Value+count;", 21, 0];
        yield return ["nullable_rhs", "int? x=null;int count=0;var y=x??=Make(ref count,true);return y.Value+count;", 8, 0];
        yield return ["nullable_empty", "int? x=null;int count=0;var y=x??=Make(ref count,false);return y is null?count+6:0;", 7, 0];
        yield return ["null_rhs", "int? x=null;var y=x??=null;return x is null&&y is null?7:0;", 7, 0];
        yield return ["default_rhs", "int? x=null;int y=x??=default;return y+x.Value+7;", 7, 0];
        yield return ["byte", "byte? x=null;byte y=x??=7;return y;", 7, 0];
        yield return ["char", "char? x=null;char y=x??='a';return y-'a'+7;", 7, 0];
        yield return ["bool", "bool? x=null;bool y=x??=true;return y&&x.Value?7:0;", 7, 0];
        yield return ["enum", "Kind? x=null;Kind y=x??=Kind.Seven;return (int)y;", 7, 0];
        yield return ["enum_zero", "Kind? x=null;Kind y=x??=0;return (int)y+7;", 7, 0];
        yield return ["struct", "Pair? x=null;Pair y=x??=new Pair{X=3,Y=4};return y.X+x.Value.Y;", 7, 0];
        yield return ["nested", "int? x=null;int? y=null;int z=x??=y??=7;return z+x.Value+y.Value;", 21, 0];
        yield return ["field", "Holder h=new();h.Value??=7;return h.Value.Value;", 7, 1];
        yield return ["index_once", "int?[] values={null,3};int i=0;int count=6;int y=values[i++]??=Next(ref count);return y+values[0].Value+i+count;", 22, 1];
        yield return ["list", "List<int?> values=new(){null};int y=values[0]??=7;return y+values[0].Value;", 14, 1];
        yield return ["span", "int?[] values={null};Span<int?> view=values;view[0]??=7;return values[0].Value;", 7, 1];
        yield return ["reference_once", "Holder h=new();int count=0;NumberSlot(ref h,ref count)??=7;return h.Value.Value+count;", 8, 1];
        yield return ["conditional_ref", "int? a=null;int? b=3;bool choose=true;(choose?ref a:ref b)??=7;return a.Value+b.Value;", 10, 0];
        yield return ["rhs_replaces_target", "int? x=null;int y=x??=SetNumber(ref x);return x.Value+y;", 14, 0];
        yield return ["generic", "int? x=null;return Fill(ref x,7)+x.Value;", 14, 0];
        yield return ["owner_missing", "Leaf? x=null;x??=new Leaf{Value=7};return ((Leaf)x).Value;", 7, 1];
        yield return ["owner_present", "Leaf? x=new Leaf{Value=7};x??=new Leaf{Value=9};return ((Leaf)x).Value;", 7, 1];
        yield return ["owner_take", "Leaf? x=null;Leaf y=x??=new Leaf{Value=7};return y.Value;", 7, 1];
        yield return ["owner_take_present", "Leaf? x=new Leaf{Value=7};Leaf y=x??=new Leaf();return y.Value;", 7, 1];
        yield return ["owner_nullable_result", "Leaf? x=null;Leaf? y=new Leaf{Value=7};Leaf? z=x??=y;return ((Leaf)z).Value;", 7, 1];
        yield return ["owner_borrow", "Leaf? x=null;int n=LeafValue(x??=new Leaf{Value=7});return n+((Leaf)x).Value;", 14, 1];
        yield return ["owner_observe", "Leaf? x=null;int n=(x??=new Leaf{Value=7}).Value;return n+((Leaf)x).Value;", 14, 1];
        yield return ["owner_field", "Holder h=new();h.Item??=new Leaf{Value=7};return ((Leaf)h.Item).Value;", 7, 2];
        yield return ["owner_element", "Leaf?[] values=new Leaf?[1];values[0]??=new Leaf{Value=7};return values[0] is null?0:7;", 7, 2];
        yield return ["owner_reentrant", "Leaf? x=null;x??=ReplaceLeaf(ref x);return ((Leaf)x).Value;", 7, 2];
        yield return ["owner_nested", "Leaf? x=null;x??=x??=new Leaf{Value=7};return ((Leaf)x).Value;", 7, 1];
        yield return ["owner_field_take", "Holder h=new();Leaf y=h.Item??=new Leaf{Value=7};h.Value=3;return y.Value+h.Value.Value;", 10, 2];
        yield return ["readonly_view", "int[]? x=null;ReadOnlySpan<int> view=(x??=new int[]{7});int n=view[0];x=null;return n;", 7, 1];
        yield return ["returned_view", "int[]? x=null;ReadOnlySpan<int> view=FillArray(ref x);return view[0];", 7, 1];
    }

    [Theory]
    [MemberData(nameof(Values))]
    public void Values_and_resources_match_csharp(string name, string body, int expected, int allocations)
    {
        _ = name;
        var source = Source(body);
        Assert.Equal(expected, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(expected, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
    }

    [Theory]
    [InlineData("int x=0;x??=7;return x;", "SHP3029")]
    [InlineData("int? x; x??=7;return 0;", "SHP2001")]
    [InlineData("int? x=null;x??=true;return 0;", "SHP1004")]
    [InlineData("int? x=null;int y;x??=(y=7);return y;", "SHP2001")]
    [InlineData("Leaf? x=new Leaf();Leaf? y=x;x??=new Leaf();return 0;", "OWN2001")]
    [InlineData("Leaf? x=null;Leaf y=x??=new Leaf();return x is null?0:1;", "OWN2001")]
    [InlineData("Leaf? x=null;Leaf? y=new Leaf();x??=y;return y is null?0:1;", "OWN2001")]
    [InlineData("Leaf? x=null;ref readonly Leaf? y=ref x;x??=new Leaf();return y is null?0:1;", "OWN2002")]
    [InlineData("Leaf?[] x=new Leaf?[1];Leaf y=x[0]??=new Leaf();return 0;", "SHP3014")]
    [InlineData("Leaf? x=null;return LeafAndNext(x??=new Leaf(),((Leaf)x).Value);", "OWN2002")]
    [InlineData("Holder h=new();h.Value??=(h=new Holder()).Value;return 0;", "OWN2002")]
    [InlineData("List<int?> x=new(){null};x[0]??=Grow(ref x);return 0;", "OWN2002")]
    [InlineData("int[]? x=null;ReadOnlySpan<int> view=(x??=new int[]{7});x=null;return view[0];", "OWN2002")]
    [InlineData("int[]? x=null;Span<int> view=(x??=new int[]{7});return view[0];", "SHP3006")]
    public void Invalid_assignments_are_rejected(string body, string code)
    {
        var compilation = FrontendTests.Compile(Source(body, "static int Grow(ref List<int?> x){x.Add(7);return 7;}"));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("static void Bad(in int? x){x??=7;}", "SHP3006")]
    [InlineData("static void Bad(out int? x){x??=7;}", "SHP2001")]
    [InlineData("static Leaf Bad(ref Leaf? x)=>x??=new Leaf();", "OWN2001")]
    [InlineData("static Leaf Bad(in Leaf? x)=>x??=new Leaf();", "SHP3006")]
    [InlineData("static ReadOnlySpan<int> Bad(){int[]? x=null;return x??=new int[]{7};}", "SHP3010")]
    public void Parameter_contracts_remain_enforced(string helper, string code)
    {
        var compilation = FrontendTests.Compile(Source("return 0;", helper));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == code);
    }

    public static IEnumerable<object[]> Properties()
    {
        yield return ["copy", "int?", "int y=c.Item??=7;return y+c.Item.Value;", 14, 1];
        yield return ["owner", "Leaf?", "int y=(c.Item??=new Leaf{Value=7}).Value;return y+(c.Item is null?0:7);", 14, 2];
        yield return ["borrow_owner", "Leaf?", "int y=LeafValue(c.Item??=new Leaf{Value=7});return y+(c.Item is null?0:7);", 14, 2];
    }

    [Theory]
    [MemberData(nameof(Properties))]
    public void Automatic_properties_preserve_stored_values(string name, string type, string body, int expected, int allocations)
    {
        _ = name;
        var source = Source("Cell c=new();" + body).Replace("class Leaf", "class Cell{public " + type + " Item{get;set;}}class Leaf");
        Assert.Equal(expected, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(expected, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
    }

    public static IEnumerable<object[]> OwnerShapes()
    {
        yield return ["string", "string? x=null;int n=(x??=$\"{7}\").ByteLength;return n+((string)x).ByteLength;", 2, 1];
        yield return ["struct_observe", "Packet? x=null;int n=(x??=new Packet{Child=new Leaf{Value=7},Tag=3}).Child.Value;return n+((Packet)x).Tag;", 10, 1];
        yield return ["struct_take", "Packet? x=null;Packet y=x??=new Packet{Child=new Leaf{Value=7},Tag=3};return y.Child.Value+y.Tag;", 10, 1];
        yield return ["list_owner", "List<Leaf?> x=new(1){null};x[0]??=new Leaf{Value=7};return x[0] is null?0:7;", 7, 2];
        yield return ["property_observe", "Cell x=new();int n=LeafValue(x.Item??=new Leaf{Value=7});return n+(x.Item is null?0:7);", 14, 2];
    }

    private static string ShapeSource(string body) => Source(body).Replace("class Leaf", "struct Packet{public Leaf Child;public int Tag;}class Cell{public Leaf? Item{get;set;}}class Leaf");

    [Theory]
    [MemberData(nameof(OwnerShapes))]
    public void Owning_payload_shapes_keep_unique_resources(string name, string body, int expected, int allocations)
    {
        _ = name;
        var compilation = FrontendTests.Compile(ShapeSource(body));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(expected, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
    }

    [Theory]
    [InlineData("class Cell{public int? Item{get;private set;}}", "Cell x=new();x.Item??=7;return 0;", "SHP1006")]
    [InlineData("class Cell{public int? Item{get;init;}}", "Cell x=new();x.Item??=7;return 0;", "SHP3051")]
    [InlineData("class Cell{public int? Item{get;}}", "Cell x=new();x.Item??=7;return 0;", "SHP3004")]
    [InlineData("class Cell{public Leaf? Item{get;set;}}", "Cell x=new();Leaf y=x.Item??=new Leaf();return 0;", "OWN2003")]
    [InlineData("struct Packet{public Leaf Child;}", "Packet? x=null;Leaf y=(x??=new Packet{Child=new Leaf()}).Child;return 0;", "OWN2006")]
    public void Setter_permissions_and_readonly_observations_are_enforced(string types, string body, string code)
    {
        var compilation = FrontendTests.Compile(Source(body).Replace("class Leaf", types + "class Leaf"));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == code);
    }

    [Fact]
    public void Reentrant_rhs_drops_the_replaced_owner_before_the_result()
    {
        var compilation = FrontendTests.Compile(Source("Leaf? x=null;x??=ReplaceLeaf(ref x);return ((Leaf)x).Value;"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(new[] { "allocate:Leaf#1", "allocate:Leaf#2", "drop:Leaf#1", "drop:Leaf#2" },
            compilation.InterpretWithResources().Events);
    }

    [Fact]
    public void Result_types_follow_the_rhs_instead_of_the_parent_context()
    {
        const string source = "static class Program{static int Main(){int? x=null;var a=x??=7;var b=x??=(int?)3;var c=x??=null;return a;}}";
        var tree = Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText(source);
        var reference = Microsoft.CodeAnalysis.CSharp.CSharpCompilation.Create("types", [tree],
            [Microsoft.CodeAnalysis.MetadataReference.CreateFromFile(typeof(object).Assembly.Location)]);
        var model = reference.GetSemanticModel(tree);
        var types = tree.GetRoot().DescendantNodes().OfType<AssignmentExpressionSyntax>()
            .Select(x => Microsoft.CodeAnalysis.ModelExtensions.GetTypeInfo(model, x).Type!.ToDisplayString()).ToArray();
        Assert.Equal(new[] { "int", "int?", "int?" }, types);
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var initializers = compilation.Lir!.Functions.Single(f => f.Symbol.Name == "Main").Slots
            .Where(d => d.Name is "a" or "b" or "c").Select(d => d.Type.Name).ToArray();
        Assert.Equal(types, initializers);
    }

    public static IEnumerable<object[]> Native() => Values()
        .Where(c => (string)c[0] is "index_once" or "reference_once" or "owner_borrow" or "returned_view")
        .SelectMany(c => new[] { false, true }.Select(optimize => c.Append((object)optimize).ToArray()));

    [WindowsTheory]
    [MemberData(nameof(Native))]
    public async Task Native_values_match_reference(string name, string body, int expected, int allocations, bool optimize)
    {
        _ = allocations;
        var compilation = FrontendTests.Compile(Source(body));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name + ".exe"), optimize);
        Assert.Equal(expected, (await ProcessRunner.RunAsync(build.ExecutablePath, [])).ExitCode);
    }

    public static IEnumerable<object[]> NativeShapes() => OwnerShapes().Where(c => (string)c[0] is "struct_take" or "property_observe")
        .SelectMany(c => new[] { false, true }.Select(optimize => c.Append((object)optimize).ToArray()));

    [WindowsTheory]
    [MemberData(nameof(NativeShapes))]
    public async Task Native_owning_shapes_match_reference(string name, string body, int expected, int allocations, bool optimize)
    {
        _ = allocations;
        var compilation = FrontendTests.Compile(ShapeSource(body));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name + ".exe"), optimize);
        Assert.Equal(expected, (await ProcessRunner.RunAsync(build.ExecutablePath, [])).ExitCode);
    }
}

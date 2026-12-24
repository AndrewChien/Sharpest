using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class SwitchExpressionTests
{
    [Theory]
    [MemberData(nameof(SwitchExpressionCases.All), MemberType = typeof(SwitchExpressionCases))]
    public void Scalar_switch_matches_independent_csharp(string name, string source, int expected, int allocations)
    {
        _ = name;
        _ = allocations;
        Assert.Equal(expected, CSharpDifferentialTests.ExecuteCSharp(source, VariantCases.CSharpAdapter));
    }

    [Theory]
    [MemberData(nameof(SwitchExpressionCases.All), MemberType = typeof(SwitchExpressionCases))]
    public void Reference_switch_preserves_values_and_resources(string name, string source, int expected, int allocations)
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
    [MemberData(nameof(SwitchExpressionCases.Native), MemberType = typeof(SwitchExpressionCases))]
    public async Task Native_switch_matches_reference(string name, string source, int expected, int allocations, bool optimize)
    {
        _ = allocations;
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name+".exe"), optimize);
        Assert.Equal(expected, (await ProcessRunner.RunAsync(build.ExecutablePath, [])).ExitCode);
    }

    [WindowsTheory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task Only_the_selected_result_can_panic(bool selected, bool optimize)
    {
        var source = VariantCases.Source("int zero=0; return "+(selected ? "true" : "false")+
            " switch { true=>1/zero, false=>7 };");
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        if (selected) Assert.Throws<SharpestPanicException>(() => compilation.Interpret());
        else Assert.Equal(7, compilation.Interpret());
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "panic.exe"), optimize);
        Assert.Equal(selected ? 70 : 7, (await ProcessRunner.RunAsync(build.ExecutablePath, [])).ExitCode);
    }

    [Theory]
    [InlineData("return 1 switch { 0=>1 };", "", "SHP3021")]
    [InlineData("return true switch { true=>1 };", "", "SHP3021")]
    [InlineData("return 1 switch { var n when n>0=>1 };", "", "SHP3021")]
    [InlineData("return 1 switch { _ when false=>1 };", "", "SHP3021")]
    [InlineData("return 1 switch { <0=>1, >0=>2 };", "", "SHP3021")]
    [InlineData("return 1 switch { _=>1, 0=>2 };", "", "SHP3022")]
    [InlineData("return 1 switch { <10=>1, 3=>2, _=>0 };", "", "SHP3022")]
    [InlineData("return 1 switch { 1 or 2=>1, 2=>2, _=>0 };", "", "SHP3022")]
    [InlineData("return true switch { true=>1, false=>2, _=>0 };", "", "SHP3022")]
    [InlineData("return 1 switch { _ when true=>1, _=>0 };", "", "SHP3022")]
    [InlineData("return 1 switch { < -2147483648=>1, _=>0 };", "", "SHP3022")]
    [InlineData("return 1 switch { > 2147483647=>1, _=>0 };", "", "SHP3022")]
    [InlineData("return 1 switch { >3 and <2=>1, _=>0 };", "", "SHP3022")]
    [InlineData("return 1 switch { true=>1, _=>0 };", "", "SHP3020")]
    [InlineData("return true switch { 1=>1, _=>0 };", "", "SHP3020")]
    [InlineData("return true switch { >false=>1, _=>0 };", "", "SHP3020")]
    [InlineData("int a=1; return 1 switch { a=>1, _=>0 };", "", "SHP3020")]
    [InlineData("return 1 switch { (2147483647+1)=>1, _=>0 };", "", "SHP3020")]
    [InlineData("return 1 switch { (1/0)=>1, _=>0 };", "", "SHP3020")]
    [InlineData("return 1 switch { checked(2147483647+1)=>1, _=>0 };", "", "SHP3020")]
    [InlineData("return 1 switch { bool a=>1, _=>0 };", "", "SHP3020")]
    [InlineData("return 1 switch { not int a=>1, _=>0 };", "", "SHP3020")]
    [InlineData("return 1 switch { 1 or var a=>a };", "", "SHP3020")]
    [InlineData("int a=0; return 1 switch { var a=>a };", "", "SHP1003")]
    [InlineData("int b=1 switch { var a=>a }; int a=0; return b;", "", "SHP1003")]
    [InlineData("int b=1 switch { var a=>a }; return a;", "", "SHP1002")]
    [InlineData("return 1 switch { var a when 1=>a };", "", "SHP1004")]
    [InlineData("return 1 switch { 0=>true, _=>1 };", "", "SHP1004")]
    [InlineData("var b=New(1) switch { _=>1 }; return b;", "", "SHP3020")]
    [InlineData("int[] a={1}; var b=true switch { true=>a.AsSpan(), false=>a.AsSpan() }; return 0;", "", "SHP3013")]
    [InlineData("int a; return 1 switch { _=>a };", "", "SHP2001")]
    [InlineData("int a; int b=1 switch { 0=>(a=2), _=>0 }; return a;", "", "SHP2001")]
    [InlineData("Leaf a=New(1); Leaf b=1 switch { _=>a }; return a.Value;", "", "OWN2001")]
    [InlineData("Leaf a=New(1); Leaf b=1 switch { 0=>a, _=>New(2) }; return a.Value;", "", "OWN2001")]
    [InlineData("Leaf a=New(1); int b=1 switch { _ when Take(a)>0=>1, _=>a.Value }; return b;", "static int Take(Leaf value)=>value.Value;", "OWN2001")]
    [InlineData("var a=Find(1); Leaf b=a.IsSome switch { true=>a.Unwrap(), false=>New(2) }; return a.IsSome?1:0;", "", "OWN2001")]
    [InlineData("return 1 switch { _=>ReadBack(New(1)).Value };", "static ref readonly Leaf ReadBack(in Leaf value)=>ref value;", "SHP3010")]
    [InlineData("return ReadBack(New(1)).Value switch { _=>1 };", "static ref readonly Leaf ReadBack(in Leaf value)=>ref value;", "SHP3010")]
    [InlineData("return 1 switch { _ when ReadBack(New(1)).Value>0=>1, _=>0 };", "static ref readonly Leaf ReadBack(in Leaf value)=>ref value;", "SHP3010")]
    public void Invalid_switch_and_ownership_are_diagnosed(string body, string helpers, string code)
    {
        var compilation = FrontendTests.Compile(VariantCases.Source(body, helpers));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == code);
    }
}

public static class SwitchExpressionCases
{
    public static string Source(string body) => VariantCases.Source(body, """
        static int Next(ref int value) { int old=value; value++; return old; }
        static bool Probe(in Leaf value, bool result) => value.Value>0 && result;
        static int Set(out int value, int number) { value=number; return number; }
        static int ReadScalar(in int value) => value;
        static int Boundary(int value) => value switch { -2147483648=>1, <0=>2, 0=>4, <2147483647=>8, _=>16 };
        static int Partition(int value) => value switch { <0=>1, >=0=>2 };
        static int Constant(int value) => value switch { (1+2*3)=>1, (~0)=>2, (1<<31)=>4, (5/2)=>8, (5%2)=>16, _=>32 };
        static Leaf Select(bool choice) => choice switch { true=>New(3), false=>New(5) };
        static OwnedIterator<Leaf> Iterate(int count) { List<Leaf> a=new(count); for(int i=0;i<count;i++) a.Add(New(i+1)); return a.IntoIter(); }
        """);

    public static IEnumerable<object[]> All()
    {
        yield return Case("once", "int a=2; int b=Next(ref a) switch { 2=>a, _=>99 }; return b*10+a;", 33);
        yield return Case("snapshot", "int a=2; int b=a++ switch { 2 when (a=7)==0=>100, 3=>200, 2=>a, _=>0 }; return b*10+a;", 77);
        yield return Case("capture_snapshot", "int a=3; return a switch { var n when (n=99)==0=>90, var m=>m };", 3);
        yield return Case("capture_copy", "int a=3; int b=a switch { var n=>(n=9) }; return b*10+a;", 93);
        yield return Case("guard_order", "int a=0; int b=1 switch { 0 when ++a>0=>99, 1 when ++a<0=>98, 1 when ++a>0=>a, _=>0 }; return b*10+a;", 22);
        yield return Case("unselected_result", "int a=0; int b=1 switch { 0=>a++, _=>++a }; return b*10+a;", 11);
        yield return Case("mutate_source", "int a=3; return a switch { _ when (a=8)==0=>99, 3=>a, _=>0 };", 8);
        yield return Case("bool_true", "return true switch { true=>7, false=>9 };", 7);
        yield return Case("bool_false", "return false switch { true=>7, false=>9 };", 9);
        yield return Case("bool_domain", "return true switch { bool value=>value?7:0 };", 7);
        yield return Case("bool_domain_guard", "return true switch { bool b when !b=>0, true=>7, false=>9 };", 7);
        yield return Case("bool_not", "return false switch { not true=>7, true=>9 };", 7);
        yield return Case("bool_union", "return true switch { true or false=>7 };", 7);
        yield return Case("bool_constant", "return false switch { (!true)=>7, _=>0 };", 7);
        yield return Case("extrema", "return Boundary(-2147483648)+Boundary(-1)+Boundary(0)+Boundary(1)+Boundary(2147483647);", 31);
        yield return Case("named_extrema", "return (-2147483648) switch { int.MinValue=>7, <int.MaxValue=>8, _=>9 };", 7);
        yield return Case("partition", "return Partition(-2147483648)+Partition(2147483647);", 3);
        yield return Case("logical", "int a=7; return a switch { not (<0 or >9) and not 5=>7, _=>0 };", 7);
        yield return Case("typed_capture", "return 7 switch { int n and >=0 and <10=>n, _=>0 };", 7);
        yield return Case("sibling_captures", "return 7 switch { int n when n<0=>n, var n=>n };", 7);
        yield return Case("discard_capture", "return 7 switch { var _=>7 };", 7);
        yield return Case("type_pattern", "return 7 switch { int=>7 };", 7);
        yield return Case("constant_true_guard", "return 7 switch { _ when 1+2==3=>7 };", 7);
        yield return Case("false_guard", "return 7 switch { _ when false=>99, _=>7 };", 7);
        yield return Case("arithmetic_constants", "return Constant(7)+Constant(-1)+Constant(-2147483648)+Constant(2)+Constant(1)+Constant(0);", 63);
        yield return Case("unchecked_constant", "return (-2147483648) switch { unchecked(2147483647+1)=>7, _=>0 };", 7);
        yield return Case("modulo_constant", "return 0 switch { (-2147483648 % -1)=>7, _=>0 };", 7);
        yield return Case("nested", "return 3 switch { var n=>n switch { <0=>0, _=>n+4 } };", 7);
        yield return Case("definite_assignment", "int a; int b=true switch { true=>(a=3), false=>(a=5) }; return a+b;", 6);
        yield return Case("out_and_ref", "int a; int b=Set(out a,3) switch { 3=>Next(ref a), _=>0 }; return a*10+b;", 43);
        yield return Case("capture_borrow", "return 7 switch { var n=>ReadScalar(in n) };", 7);
        yield return Case("struct_result", "Numbers a=7 switch { 7=>new() { First=3, Second=4 }, _=>default }; return a.First+a.Second;", 7);
        yield return Case("class_result", "Leaf a=1 switch { 0=>New(99), _=>New(7) }; return a.Value;", 7, 1);
        yield return Case("owned_struct_result", "Owner a=true switch { true=>Own(3), false=>Own(99) }; return a.Child.Value+a.Tag;", 7, 1);
        yield return Case("owned_move", "Leaf a=New(7); Leaf b=New(3); Leaf c=false switch { true=>b, false=>a }; return c.Value;", 7, 2);
        yield return Case("owned_assignment", "Leaf a=New(1); a=1 switch { 1=>New(7), _=>New(99) }; return a.Value;", 7, 2);
        yield return Case("owned_field", "Shelf a=new() { Item=Option<Owner>.Some(Own(1)), Outcome=Result<Leaf,Leaf>.Ok(New(2)) }; a.Item=true switch { true=>Option<Owner>.Some(Own(7)), false=>Option<Owner>.None }; return a.Item.Unwrap().Child.Value;", 7, 4);
        yield return Case("variant_result", "var a=1 switch { 0=>Option<Owner>.None, _=>Option<Owner>.Some(Own(7)) }; return a.Unwrap().Child.Value;", 7, 1);
        yield return Case("result_payload_ok", "var a=Result<Owner,Leaf>.Ok(Own(7)); Leaf b=a.IsOk switch { true=>a.Unwrap().Child, false=>a.UnwrapErr() }; return b.Value;", 7, 1);
        yield return Case("result_payload_err", "var a=Result<Owner,Leaf>.Err(New(7)); Leaf b=a.IsOk switch { true=>a.Unwrap().Child, false=>a.UnwrapErr() }; return b.Value;", 7, 1);
        yield return Case("array_result", "Leaf[] a=1 switch { 0=>new Leaf[]{New(99)}, _=>new Leaf[]{New(3),New(4)} }; return a[0].Value+a[1].Value;", 7, 3);
        yield return Case("list_result", "List<Leaf> a=true switch { true=>new(1), false=>new(9) }; a.Add(New(7)); return a[0].Value;", 7, 2);
        yield return Case("iterator_result", "var a=false switch { true=>Iterate(3), false=>Iterate(2) }; foreach(var x in a) return x.Value+6; return 0;", 7, 3);
        yield return Case("return_result", "return Select(false).Value;", 5, 1);
        yield return Case("guard_temporary", "Leaf a=1 switch { var n when Probe(New(1),false)=>New(99), _=>New(7) }; return a.Value;", 7, 2);
        yield return Case("loop_reentry", "int total=0; for(int i=0;i<4;i++) { Leaf a=i switch { 0=>New(1), var n=>New(n) }; total+=a.Value; } return total;", 7, 4);
    }

    private static object[] Case(string name, string body, int expected, int allocations = 0) => [name, Source(body), expected, allocations];

    public static IEnumerable<object[]> Native() => All().SelectMany(c => new[] { c.Concat(new object[] { false }).ToArray(), c.Concat(new object[] { true }).ToArray() });
}

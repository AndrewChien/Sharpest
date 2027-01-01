using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class VariantPatternTests
{
    [Theory]
    [MemberData(nameof(VariantPatternCases.All), MemberType = typeof(VariantPatternCases))]
    public void Property_patterns_match_independent_csharp(string name, string source, int expected, int allocations)
    {
        _ = name;
        _ = allocations;
        Assert.Equal(expected, CSharpDifferentialTests.ExecuteCSharp(source, VariantPatternCases.Adapter));
    }

    [Theory]
    [MemberData(nameof(VariantPatternCases.All), MemberType = typeof(VariantPatternCases))]
    public void Reference_match_transfers_only_selected_payload(string name, string source, int expected, int allocations)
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
    [MemberData(nameof(VariantPatternCases.Native), MemberType = typeof(VariantPatternCases))]
    public async Task Native_match_preserves_patterns_and_guard_order(string name, string source, int expected, int allocations, bool optimize)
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
    public async Task Only_selected_payload_result_can_panic(bool some, bool optimize)
    {
        var compilation = FrontendTests.Compile(VariantCases.Source("int zero=0; return Find("+(some?"1":"-1")+
            ") switch { {IsSome:true,Value:var x}=>x.Value/zero, _=>7 };"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        if (some) Assert.Throws<SharpestPanicException>(() => compilation.Interpret());
        else Assert.Equal(7, compilation.Interpret());
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "panic.exe"), optimize);
        Assert.Equal(some?70:7, (await ProcessRunner.RunAsync(build.ExecutablePath, [])).ExitCode);
    }

    [Theory]
    [InlineData("return Find(1) switch { {IsSome:true,Value:{Value:var x}}=>x, _=>0 };", 1, 1)]
    [InlineData("int[] a={1}; var b=Find(1) switch { _=>a.AsSpan() }; return 0;", 0, 2)]
    public void Nested_payload_patterns_and_view_results_preserve_resources(string body, int expected, int allocations)
    {
        var source = VariantCases.Source(body);
        Assert.Equal(expected, CSharpDifferentialTests.ExecuteCSharp(source, VariantPatternCases.Adapter));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(expected, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
        compilation.EmitLlvm();
    }

    [Theory]
    [InlineData("return Find(1) switch { {IsSome:true}=>1 };", "", "SHP3021")]
    [InlineData("return Option<int>.Some(1) switch { {IsSome:true,Value:>0}=>1, {IsNone:true}=>0 };", "", "SHP3021")]
    [InlineData("return Find(1) switch { {IsSome:true}=>1, {IsSome:false}=>0, _=>2 };", "", "SHP3022")]
    [InlineData("return Find(1) switch { {IsSome:true,IsNone:true}=>1, _=>0 };", "", "SHP3022")]
    [InlineData("return Option<bool>.Some(true) switch { {IsSome:true,Value:true or false}=>1, {IsSome:true}=>2, {IsNone:true}=>0 };", "", "SHP3022")]
    [InlineData("return Find(1) switch { {Value:var x}=>x.Value, _=>0 };", "", "SHP3023")]
    [InlineData("return Find(1) switch { {IsSome:false,Value:var x}=>1, _=>0 };", "", "SHP3023")]
    [InlineData("return Find(1) switch { {IsOk:true}=>1, _=>0 };", "", "SHP3023")]
    [InlineData("return Find(1) switch { {IsSome:true,Error:var x}=>1, _=>0 };", "", "SHP3023")]
    [InlineData("return Find(1) switch { {Missing:var x}=>1, _=>0 };", "", "SHP3023")]
    [InlineData("return Find(1) switch { {IsSome:true,IsSome:true}=>1, _=>0 };", "", "SHP3023")]
    [InlineData("bool a=true; return Find(1) switch { {IsSome:a}=>1, _=>0 };", "", "SHP3023")]
    [InlineData("return Find(1) switch { {IsSome:var x}=>1, _=>0 };", "", "SHP3023")]
    [InlineData("return Find(1) switch { {IsSome:true,Value:int x}=>x, _=>0 };", "", "SHP3023")]
    [InlineData("return Option<int>.Some(1) switch { {IsSome:true,Value:true}=>1, _=>0 };", "", "SHP3020")]
    [InlineData("return Find(1) switch { not {IsSome:true,Value:var x}=>1, _=>0 };", "", "SHP3020")]
    [InlineData("return Find(1) switch { {IsSome:true,Value:var x} or {}=>1 };", "", "SHP3020")]
    [InlineData("return Find(1) switch { {IsSome:true,Value:var x} and {IsSome:true,Value:var y}=>1, _=>0 };", "", "SHP3023")]
    [InlineData("return Find(1) switch { {IsSome:true,Value:var x} all=>1, _=>0 };", "", "SHP3023")]
    [InlineData("int x=0; return Find(1) switch { {IsSome:true,Value:var x}=>1, _=>0 };", "", "SHP1003")]
    [InlineData("return Find(1) switch { {IsSome:true,Value:var x}=>1, _=>x.Value };", "", "SHP1002")]
    [InlineData("var a=Find(1); int b=a switch { _=>1 }; return a.IsSome?1:0;", "", "OWN2001")]
    [InlineData("return Find(1) switch { {IsSome:true,Value:var x} when (x.Value=7)>0=>1, _=>0 };", "", "SHP3006")]
    [InlineData("return Find(1) switch { {IsSome:true,Value:var x} when Take(x)>0=>1, _=>0 };", "static int Take(Leaf x)=>x.Value;", "OWN2006")]
    [InlineData("return Find(1) switch { {IsSome:true,Value:var x} when Change(ref x)>0=>1, _=>0 };", "static int Change(ref Leaf x)=>x.Value;", "SHP3006")]
    [InlineData("return Option<Owner>.Some(Own(1)) switch { {IsSome:true,Value:var x} when Take(x.Child)>0=>1, _=>0 };", "static int Take(Leaf x)=>x.Value;", "OWN2006")]
    [InlineData("return Option<Option<Leaf>>.Some(Find(1)) switch { {IsSome:true,Value:var x} when x.Unwrap().Value>0=>1, _=>0 };", "", "OWN2006")]
    [InlineData("return Option<List<Leaf>>.Some(new(1)) switch { {IsSome:true,Value:var x} when x.IntoArray().Length>0=>1, _=>0 };", "", "OWN2006")]
    [InlineData("return Find(1) switch { var x when x.Unwrap().Value>0=>1, _=>0 };", "", "OWN2006")]
    [InlineData("return 0;", "static int Bad(in Option<Leaf> a)=>a switch { _=>1 };", "OWN2006")]
    [InlineData("Option<int> a; return a switch { _=>1 };", "", "SHP2001")]
    [InlineData("int a; int b=Find(1) switch { {IsSome:true}=>(a=1), _=>0 }; return a;", "", "SHP2001")]
    [InlineData("return Find(1) switch { {IsSome:true,Value:var x}=>ReadBack(New(1)).Value, _=>0 };", "static ref readonly Leaf ReadBack(in Leaf x)=>ref x;", "SHP3010")]
    [InlineData("var a=Find(1); return a switch { {IsSome:true,Value:var x} when a.IsSome=>1, _=>0 };", "", "OWN2001")]
    [InlineData("return Find(1) switch { Option<int> x=>1 };", "", "SHP3023")]
    [InlineData("return Find(1) switch { {IsSome:true,Value:var x}=>1, _=>0 }; int x=2;", "", "SHP1003")]
    [InlineData("return Find(1) switch { {IsSome:true,Value:var x} when Set(out x)>0=>1, _=>0 };", "static int Set(out Leaf value) {value=New(3);return 1;}", "SHP3006")]
    [InlineData("return Find(1) switch { {IsSome:true,Value:var x} when (x=New(3)).Value>0=>1, _=>0 };", "", "SHP3006")]
    [InlineData("return Find(1) switch { {IsSome:true,Value:var x} when ReadBack(New(1)).Value>0=>1, _=>0 };", "static ref readonly Leaf ReadBack(in Leaf x)=>ref x;", "SHP3010")]
    [InlineData("var a=Find(1) switch { _=>Nothing() }; return 0;", "static void Nothing() {}", "SHP1004")]
    public void Invalid_variant_patterns_and_guard_consumption_are_rejected(string body, string helpers, string code)
    {
        var compilation = FrontendTests.Compile(VariantCases.Source(body, helpers));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == code);
    }
}

public static class VariantPatternCases
{
    public static readonly string Adapter = VariantCases.CSharpAdapter
        .Replace("public T Unwrap() => some", "public T Value => Unwrap(); public T Unwrap() => some")
        .Replace("public T Unwrap() => IsOk", "public T Value => Unwrap(); public E Error => UnwrapErr(); public T Unwrap() => IsOk");

    public static string Source(string body) => VariantCases.Source(body, """
        static Option<int> Next(ref int value) { int old=value; value++; return Option<int>.Some(old); }
        static bool Probe(in Leaf value, bool answer) => value.Value>0 && answer;
        static int ReadLeaf(in Leaf value)=>value.Value;
        static int Classify(Option<int> value)=>value switch
        {
            {IsSome:true,Value:int.MinValue}=>1,
            {IsSome:true,Value:<0}=>2,
            {IsSome:true,Value:0}=>4,
            {IsSome:true,Value:<int.MaxValue}=>8,
            {IsSome:true}=>16,
            {IsNone:true}=>32
        };
        static Leaf Extract(ref Option<Leaf> value)
        {
            Leaf answer=value switch { {IsSome:true,Value:var item}=>item, _=>New(99) };
            value=Option<Leaf>.None;
            return answer;
        }
        static int Output(out Leaf value)
        {
            value=Find(7) switch { {IsSome:true,Value:var item}=>item, _=>New(99) };
            return 1;
        }
        static Leaf Select(bool flag)
        {
            var value=flag?Result<Owner,Leaf>.Ok(Own(7)):Result<Owner,Leaf>.Err(New(9));
            return value switch { {IsOk:true,Value:var owner}=>owner.Child, {IsErr:true,Error:var error}=>error };
        }
        """);

    public static IEnumerable<object[]> All()
    {
        yield return Case("some_int", "return Option<int>.Some(7) switch { {IsSome:true,Value:var x}=>x, {IsNone:true}=>0 };", 7);
        yield return Case("none", "return Option<Leaf>.None switch { {IsSome:true,Value:var x}=>x.Value, {IsNone:true}=>7 };", 7);
        yield return Case("some_leaf", "return Find(7) switch { {IsSome:true,Value:var x}=>x.Value, {IsNone:true}=>0 };", 7, 1);
        yield return Case("negative_status", "return Find(7) switch { {IsNone:false,Value:var x}=>x.Value, {IsSome:false}=>0 };", 7, 1);
        yield return Case("payload_first", "return Find(7) switch { {Value:var x,IsSome:true}=>x.Value, _=>0 };", 7, 1);
        yield return Case("once", "int n=7; int a=Next(ref n) switch { {IsSome:true,Value:var x}=>x, _=>0 }; return a*10+n;", 78);
        yield return Case("copy_source", "var a=Option<int>.Some(3); int b=a switch { {IsSome:true,Value:var x}=>x, _=>0 }; return b+a.Unwrap();", 6);
        yield return Case("snapshot", "var a=Option<int>.Some(3); return a switch { {IsSome:true,Value:var x} when (a=Option<int>.Some(9)).Unwrap()==0=>99, {IsSome:true,Value:var y}=>y+a.Unwrap(), _=>0 };", 12);
        yield return Case("bool_niche", "return Option<bool>.Some(false) switch { {IsSome:true,Value:true}=>0, {IsSome:true,Value:false}=>7, {IsSome:false}=>0 };", 7);
        yield return Case("bool_none", "return Option<bool>.None switch { {IsSome:true,Value:true or false}=>0, {IsNone:true}=>7 };", 7);
        yield return Case("ranges_extrema", "return Classify(Option<int>.Some(-2147483648))+Classify(Option<int>.Some(-1))+Classify(Option<int>.Some(0))+Classify(Option<int>.Some(1))+Classify(Option<int>.Some(2147483647))+Classify(Option<int>.None);", 63);
        yield return Case("logical_payload", "return Option<int>.Some(7) switch { {IsSome:true,Value:not (<0 or >9) and not 5}=>7, _=>0 };", 7);
        yield return Case("logical_variant", "return Find(-1) switch { not {IsSome:true}=>7, {IsSome:true}=>0 };", 7);
        yield return Case("variant_or", "return Find(7) switch { {IsSome:true} or {IsNone:true}=>7 };", 7, 1);
        yield return Case("variant_and", "return Find(7) switch { {IsSome:true,Value:var x} and not {IsNone:true}=>x.Value, _=>0 };", 7, 1);
        yield return Case("bool_guard_mutation", "return Option<bool>.Some(true) switch { {IsSome:true,Value:var x} when !(x=false)=>x?99:7, _=>0 };", 7);
        yield return Case("int_guard_mutation", "return Option<int>.Some(3) switch { {IsSome:true,Value:var x} when (x=7)>0=>x, _=>0 };", 7);
        yield return Case("capture_retry", "return Option<int>.Some(3) switch { {IsSome:true,Value:var x} when (x=9)==0=>99, {IsSome:true,Value:var x}=>x, _=>0 };", 3);
        yield return Case("owned_guard_false", "return Find(7) switch { {IsSome:true,Value:var x} when Probe(in x,false)=>99, {IsSome:true,Value:var x}=>x.Value, _=>0 };", 7, 1);
        yield return Case("owned_guard_true", "return Find(7) switch { {IsSome:true,Value:var x} when Probe(in x,true)=>x.Value, _=>0 };", 7, 1);
        yield return Case("guard_allocations", "return Find(7) switch { {IsSome:true,Value:var x} when Probe(New(1),false)=>99, {IsSome:true,Value:var x} when Probe(New(2),true)=>x.Value, _=>0 };", 7, 3);
        yield return Case("not_active_guard", "return Find(-1) switch { {IsSome:true,Value:var x} when Probe(New(99),true)=>99, _=>7 };", 7);
        yield return Case("copy_struct", "return Option<Numbers>.Some(new() {First=3,Second=4}) switch { {IsSome:true,Value:var x}=>x.First+x.Second, _=>0 };", 7);
        yield return Case("owned_struct", "return Option<Owner>.Some(Own(3)) switch { {IsSome:true,Value:var x}=>x.Child.Value+x.Tag, _=>0 };", 7, 1);
        yield return Case("guard_owned_struct", "return Option<Owner>.Some(Own(7)) switch { {IsSome:true,Value:var x} when ReadLeaf(in x.Child)==7=>x.Child.Value, _=>0 };", 7, 1);
        yield return Case("body_mutable", "return Find(1) switch { {IsSome:true,Value:var x}=>(x.Value=7), _=>0 };", 7, 1);
        yield return Case("result_ok", "return Result<int,bool>.Ok(7) switch { {IsOk:true,Value:var x}=>x, {IsErr:true,Error:var error}=>error?1:0 };", 7);
        yield return Case("result_err", "return Result<int,bool>.Err(true) switch { {IsOk:false,Error:var x}=>x?7:0, {IsErr:false,Value:var x}=>x };", 7);
        yield return Case("owned_ok", "return Select(true).Value;", 7, 1);
        yield return Case("owned_err", "return Select(false).Value;", 9, 1);
        yield return Case("whole_copy", "return Option<int>.Some(7) switch { var x=>x.Unwrap() };", 7);
        yield return Case("whole_owned", "return Find(7) switch { var x=>x.Unwrap().Value };", 7, 1);
        yield return Case("whole_owned_guard", "return Find(7) switch { var x when x.IsNone=>99, var y=>y.Unwrap().Value };", 7, 1);
        yield return Case("empty_property", "return Find(7) switch { {}=>7 };", 7, 1);
        yield return Case("typed_pattern", "return Find(7) switch { Option<Leaf> {IsSome:true,Value:Leaf x}=>x.Value, _=>0 };", 7, 1);
        yield return Case("payload_type_only", "return Find(7) switch { {IsSome:true,Value:Leaf}=>7, _=>0 };", 7, 1);
        yield return Case("whole_typed", "return Find(7) switch { Option<Leaf> x=>x.Unwrap().Value };", 7, 1);
        yield return Case("copy_whole_and_payload", "return Option<int>.Some(3) switch { {IsSome:true,Value:var n} all=>n+all.Unwrap(), _=>0 };", 6);
        yield return Case("nested_match", "return Option<Option<Leaf>>.Some(Find(7)) switch { {IsSome:true,Value:var x}=>x switch { {IsSome:true,Value:var y}=>y.Value, _=>0 }, _=>0 };", 7, 1);
        yield return Case("array_payload", "return Option<Leaf[]>.Some(new Leaf[]{New(3),New(4)}) switch { {IsSome:true,Value:var x}=>x[0].Value+x[1].Value, _=>0 };", 7, 3);
        yield return Case("list_payload", "List<Leaf> a=new(1); a.Add(New(7)); return Option<List<Leaf>>.Some(a) switch { {IsSome:true,Value:var x}=>x[0].Value, _=>0 };", 7, 2);
        yield return Case("field_payload", "Shelf h=new() { Item=Option<Owner>.Some(Own(7)),Outcome=Result<Leaf,Leaf>.Err(New(1)) }; return h.Item switch { {IsSome:true,Value:var x}=>x.Child.Value, _=>0 };", 7, 3);
        yield return Case("owning_result", "Leaf a=Find(7) switch { {IsSome:true,Value:var x}=>x, _=>New(99) }; return a.Value;", 7, 1);
        yield return Case("dropped_binding", "return Find(7) switch { {IsSome:true,Value:var x}=>7, _=>0 };", 7, 1);
        yield return Case("discard_payload", "return Find(7) switch { {IsSome:true,Value:_}=>7, _=>0 };", 7, 1);
        yield return Case("ref_restore", "var a=Find(7); Leaf b=Extract(ref a); return a.IsNone?b.Value:0;", 7, 1);
        yield return Case("out_result", "Leaf a; int b=Output(out a); return a.Value+b;", 8, 1);
        yield return Case("owned_bool_niche", "var a=Result<Leaf,bool>.Err(false); return a switch { {IsErr:true,Error:false}=>7, {IsErr:true,Error:true}=>0, {IsOk:true,Value:var x}=>x.Value };", 7);
        yield return Case("guard_loop_reentry", "int n=0; for(int i=0;i<4;i++) n+=Find(i) switch { {IsSome:true,Value:var x} when Probe(in x,false)=>99, {IsSome:true,Value:var x}=>x.Value, _=>0 }; return n;", 6, 4);
        yield return Case("guard_copy_struct_mutation", "return Option<Numbers>.Some(new() {First=3,Second=4}) switch { {IsSome:true,Value:var x} when (x.First=7)>0=>x.First+x.Second, _=>0 };", 11);
        yield return Case("guard_whole_copy_mutation", "return Option<int>.Some(3) switch { var x when (x=Option<int>.Some(7)).IsSome=>x.Unwrap(), _=>0 };", 7);
        yield return Case("loop_reentry", "int n=0; for(int i=0;i<4;i++) n+=Find(i) switch { {IsSome:true,Value:var x}=>x.Value, _=>0 }; return n;", 6, 4);
    }

    private static object[] Case(string name,string body,int expected,int allocations=0) => [name,Source(body),expected,allocations];
    public static IEnumerable<object[]> Native() => All().SelectMany(c => new[] {c.Concat(new object[]{false}).ToArray(),c.Concat(new object[]{true}).ToArray()});
}

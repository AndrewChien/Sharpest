using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class VariantSwitchStatementTests
{
    private static string Source(string body, bool reference = false)
    {
        // The C# adapter exposes independent getters; its flow analysis cannot
        // infer their closed-state invariant. Sharpest checks the original flow.
        var fallback = reference ? "throw new System.InvalidOperationException();" : "";
        var flag = "static int Flag(Option<bool> value){switch(value){case {IsSome:true,Value:true}:return 1;case {IsSome:true,Value:false}:return 2;case {IsNone:true}:return 4;}"+fallback+"}";
        var select = "static Leaf Select(bool ok){var value=ok?Result<Owner,Leaf>.Ok(Own(7)):Result<Owner,Leaf>.Err(New(9));switch(value){case {IsOk:true,Value:var owner}:return owner.Child;case {IsErr:true,Error:var error}:return error;}"+fallback+"}";
        return VariantCases.Source(reference ? body.Replace("int result;", "int result=-99;")+fallback : body, """
        static Option<int> Next(ref int calls){calls++;return Option<int>.Some(7);}
        static bool ReplaceCopy(ref Option<int> value){value=Option<int>.Some(8);return false;}
        static bool Probe(in Leaf value)=>value.Value<0;
        static int Consume(Leaf value)=>value.Value;
        static bool Output(out Leaf value){value=New(7);return false;}
        static bool Number(out int value){value=7;return false;}
        static ref readonly Leaf Back(in Leaf value)=>ref value;
        static Leaf Extract(ref Option<Leaf> value){switch(value){case {IsSome:true,Value:var item}:value=Option<Leaf>.None;return item;default:value=Option<Leaf>.None;return New(0);}}
        """+flag+select);
    }

    public static IEnumerable<object[]> Values()
    {
        yield return ["some", "switch(Option<int>.Some(7)){case {IsSome:true,Value:var number}:return number;case {IsNone:true}:return 0;}", 7, 0];
        yield return ["none", "switch(Find(-1)){case {IsNone:true}:return 7;default:return 0;}", 7, 0];
        yield return ["negative_status", "switch(Find(7)){case {IsNone:false,Value:var leaf}:return leaf.Value;case {IsSome:false}:return 0;}", 7, 1];
        yield return ["property_order", "switch(Find(7)){case {Value:var leaf,IsSome:true}:return leaf.Value;default:return 0;}", 7, 1];
        yield return ["ranges", "int result;switch(Result<bool,int>.Err(-7)){case {IsOk:true}:result=0;break;case {IsErr:true,Error:<0 and var number}:result=-number;break;case {IsErr:true,Error:>=0}:result=1;break;}return result;", 7, 0];
        yield return ["bool_niche", "return Flag(Option<bool>.Some(true))+Flag(Option<bool>.Some(false))+Flag(Option<bool>.None);", 7, 0];
        yield return ["logic", "switch(Option<int>.Some(7)){case {IsSome:true,Value:not(<0 or >9) and not 5}:return 7;default:return 0;}", 7, 0];
        yield return ["not_state", "switch(Find(-1)){case not {IsSome:true}:return 7;case {IsSome:true}:return 0;}", 7, 0];
        yield return ["or_state", "switch(Find(7)){case {IsSome:true} or {IsNone:true}:return 7;}", 7, 1];
        yield return ["and_state", "switch(Find(7)){case {IsSome:true,Value:var item} and not {IsNone:true}:return item.Value;default:return 0;}", 7, 1];
        yield return ["snapshot", "var value=Option<int>.Some(7);switch(value){case {IsSome:true} when ReplaceCopy(ref value):return 0;case {IsSome:true,Value:var number}:return number+value.Unwrap();default:return 1;}", 15, 0];
        yield return ["once", "int calls=0;switch(Next(ref calls)){case {IsSome:true,Value:var number}:return number+calls;default:return 0;}", 8, 0];
        yield return ["copy_retry", "switch(Option<int>.Some(7)){case {IsSome:true,Value:var number} when ++number<0:return 0;case {IsSome:true,Value:var number}:return number;default:return 1;}", 7, 0];
        yield return ["copy_whole_payload", "switch(Option<int>.Some(3)){case {IsSome:true,Value:var number} whole:return number+whole.Unwrap();default:return 0;}", 6, 0];
        yield return ["whole_owned", "switch(Find(7)){case var whole:return whole.Unwrap().Value;}", 7, 1];
        yield return ["whole_typed", "switch(Find(7)){case Option<Leaf> whole:return whole.Unwrap().Value;}", 7, 1];
        yield return ["whole_type_only", "switch(Find(7)){case Option<Leaf>:return 7;}", 7, 1];
        yield return ["payload_type_only", "switch(Find(7)){case {IsSome:true,Value:Leaf}:return 7;default:return 0;}", 7, 1];
        yield return ["typed_properties", "switch(Find(7)){case Option<Leaf> {IsSome:true,Value:Leaf item}:return item.Value;default:return 0;}", 7, 1];
        yield return ["owned_retry", "switch(Find(7)){case {IsSome:true,Value:var item} when Probe(in item):return 0;case {IsSome:true,Value:var item}:return item.Value;default:return 1;}", 7, 1];
        yield return ["whole_retry", "switch(Find(7)){case var first when first.IsNone:return 0;case var whole:return whole.Unwrap().Value;}", 7, 1];
        yield return ["owned_mutable_body", "switch(Find(1)){case {IsSome:true,Value:var item}:item.Value=7;return item.Value;default:return 0;}", 7, 1];
        yield return ["owned_struct", "switch(Option<Owner>.Some(Own(3))){case {IsSome:true,Value:var owner}:return owner.Child.Value+owner.Tag;default:return 0;}", 7, 1];
        yield return ["owned_result_ok", "return Select(true).Value;", 7, 1];
        yield return ["owned_result_err", "return Select(false).Value;", 9, 1];
        yield return ["result_copy_error", "switch(Result<Leaf,bool>.Err(false)){case {IsErr:true,Error:false}:return 7;case {IsErr:true,Error:true}:return 0;case {IsOk:true}:return 1;}", 7, 0];
        yield return ["result_copy_ok", "switch(Result<int,Leaf>.Ok(7)){case {IsOk:true,Value:var number}:return number;case {IsErr:true}:return 0;}", 7, 0];
        yield return ["default_first", "switch(Option<int>.Some(7)){default:return 0;case {IsSome:true,Value:7}:return 7;}", 7, 0];
        yield return ["grouped", "switch(Find(-1)){case {IsSome:true}:case {IsNone:true}:return 7;}", 7, 0];
        yield return ["no_match", "switch(Find(7)){case {IsNone:true}:return 0;}Leaf next=New(7);return next.Value;", 7, 2];
        yield return ["empty", "switch(Find(7)){}Leaf next=New(7);return next.Value;", 7, 2];
        yield return ["discard", "switch(Find(7)){case {IsSome:true,Value:_}:break;}return 7;", 7, 1];
        yield return ["goto_captured", "switch(Find(7)){case {IsSome:true,Value:var item}:goto default;default:{Leaf next=New(7);return next.Value;}}", 7, 2];
        yield return ["goto_retained", "switch(Find(7)){case {IsSome:true}:goto default;default:{Leaf next=New(7);return next.Value;}}", 7, 2];
        yield return ["guard_outputs", "switch(Option<int>.Some(7)){case {IsSome:true} when Output(out var leaf):return 0;default:{Leaf next=New(7);return next.Value;}}", 7, 2];
        yield return ["grouped_outputs", "switch(Option<int>.Some(7)){case {IsSome:true} when Output(out var first):case {IsSome:true} when Output(out var second):return 0;default:return 7;}", 7, 2];
        yield return ["nested", "switch(Option<Option<Leaf>>.Some(Find(7))){case {IsSome:true,Value:var inner}:switch(inner){case {IsSome:true,Value:var leaf}:return leaf.Value;default:return 0;}default:return 1;}", 7, 1];
        yield return ["ref_restore", "var value=Find(7);Leaf leaf=Extract(ref value);return value.IsNone?leaf.Value:0;", 7, 1];
        yield return ["continue", "int result=0;for(int i=0;i<3;i++){switch(Find(7)){case {IsSome:true,Value:var item}:result+=item.Value;continue;default:return 0;}}return result;", 21, 3];
        yield return ["array_payload", "switch(Option<Leaf[]>.Some(new Leaf[]{New(3),New(4)})){case {IsSome:true,Value:var items}:return items[0].Value+items[1].Value;default:return 0;}", 7, 3];
    }

    [Theory]
    [MemberData(nameof(Values))]
    public void Statement_patterns_and_resources_match_csharp(string name, string body, int expected, int allocations)
    {
        _ = name;
        var source = Source(body);
        Assert.Equal(expected, CSharpDifferentialTests.ExecuteCSharp(Source(body, reference: true), VariantPatternCases.Adapter));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(expected, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
    }

    [Theory]
    [InlineData("switch(Find(7)){case {Value:var item}:break;}return 0;", "SHP3023")]
    [InlineData("switch(Find(7)){case {IsOk:true}:break;}return 0;", "SHP3023")]
    [InlineData("switch(Find(7)){case {IsSome:true,Error:var item}:break;}return 0;", "SHP3023")]
    [InlineData("switch(Find(7)){case {IsSome:true,IsNone:true}:break;}return 0;", "SHP3022")]
    [InlineData("switch(Find(7)){case {IsSome:true}:break;case {IsSome:true,Value:var item}:break;}return 0;", "SHP3022")]
    [InlineData("switch(Find(7)){case {IsSome:true,Value:var item} or {}:break;}return 0;", "SHP3020")]
    [InlineData("switch(Find(7)){case {IsSome:true,Value:var item} whole:break;}return 0;", "SHP3023")]
    [InlineData("switch(Find(7)){case {IsSome:true,Value:var first} and {IsSome:true,Value:var second}:break;}return 0;", "SHP3023")]
    [InlineData("switch(Find(7)){case {IsSome:true,Value:var item} when Consume(item)>0:break;}return 0;", "OWN2006")]
    [InlineData("switch(Find(7)){case {IsSome:true,Value:var item} when (item.Value=8)>0:break;}return 0;", "SHP3006")]
    [InlineData("switch(Find(7)){case {IsSome:true,Value:var item} when Back(New(1)).Value>0:break;}return 0;", "SHP3010")]
    [InlineData("var value=Find(7);switch(value){}return value.IsSome?7:0;", "OWN2001")]
    [InlineData("switch(Find(7)){case {IsSome:true,Value:var item}:break;}return item.Value;", "SHP1002")]
    [InlineData("int result;switch(Option<int>.Some(7)){case {IsSome:true}:result=7;break;}return result;", "SHP2001")]
    [InlineData("int result;switch(Result<bool,int>.Err(7)){case {IsOk:true}:result=0;break;case {IsErr:true,Error:>0}:result=7;break;}return result;", "SHP2001")]
    [InlineData("int result;switch(Option<int>.Some(7)){case {} when Number(out result):return 0;default:return result;}", "SHP2001")]
    [InlineData("switch(Option<int>.Some(7)){case {IsSome:true,Value:var first} when first<0:case {IsSome:true,Value:var second}:return first;default:return 0;}", "SHP2001")]
    [InlineData("switch(Find(7)){case {IsSome:true}:goto default;default:case {IsSome:false,Value:var item}:return item.Value;}", "SHP3023")]
    [InlineData("switch(Option<int>.Some(7)){case {IsNone:true}:goto default;default:case {IsSome:true,Value:var number}:return number;}", "SHP2001")]
    [InlineData("switch(Find(7)){case null:return 7;}return 0;", "SHP3020")]
    [InlineData("switch(Find(7)){case 7:return 7;}return 0;", "SHP3020")]
    [InlineData("switch(Find(7)){case {}:goto case null;}", "SHP3020")]
    [InlineData("switch(Option<int>.Some(7)){case {}:goto case 7;}", "SHP3020")]
    [InlineData("switch(Find(7)){case {IsSome:true}:break;case {IsNone:true}:goto default;}return 0;", "SHP3025")]
    public void Pattern_permissions_scope_and_direct_entries_are_checked(string body, string code) => Reject(Source(body), code);

    [Theory]
    [InlineData("static int Bad(in Option<Leaf> value){switch(value){}return 0;}", "OWN2006")]
    [InlineData("static int Bad(ref Result<Leaf,int> value){switch(value){}return 0;}", "OWN2001")]
    [InlineData("static ref int Bad(Option<Leaf> value,ref int fallback){switch(value){case {IsSome:true,Value:var item}:return ref item.Value;default:return ref fallback;}}", "SHP3010")]
    public void Borrowed_owners_and_return_sources_remain_checked(string helper, string code) =>
        Reject(VariantCases.Source("return 0;", helper), code);

    [Fact]
    public void Bare_payload_type_must_match_the_active_payload() =>
        Reject(Source("switch(Find(7)){case {IsSome:true,Value:Owner}:return 7;default:return 0;}"), "SHP3023");

    private static void Reject(string source, string code)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
    }

    [Fact]
    public void Captured_and_retained_snapshots_have_distinct_cleanup_points()
    {
        foreach (var name in new[] { "no_match", "empty", "goto_captured", "guard_outputs" })
            Events(name, ["allocate:Leaf#1", "drop:Leaf#1", "allocate:Leaf#2", "drop:Leaf#2"]);
        foreach (var name in new[] { "goto_retained", "grouped_outputs" })
            Events(name, ["allocate:Leaf#1", "allocate:Leaf#2", "drop:Leaf#2", "drop:Leaf#1"]);

        static void Events(string name, string[] expected)
        {
            var row = Values().Single(row => (string)row[0] == name);
            var compilation = FrontendTests.Compile(Source((string)row[1]));
            Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
            Assert.Equal(expected, compilation.InterpretWithResources().Events);
        }
    }

    public static IEnumerable<object[]> NativeValues() => Values()
        .Where(row => (string)row[0] is "ranges" or "bool_niche" or "owned_result_err" or "whole_owned" or "goto_captured")
        .SelectMany(row => new[] { row.Append(false).ToArray(), row.Append(true).ToArray() });

    [WindowsTheory]
    [MemberData(nameof(NativeValues))]
    public async Task Native_statement_patterns_preserve_values(string name, string body, int expected, int allocations, bool optimize)
    {
        _ = allocations;
        var compilation = FrontendTests.Compile(Source(body));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name+".exe"), optimize);
        Assert.Equal(expected, (await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(10))).ExitCode);
    }
}

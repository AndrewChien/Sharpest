using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class VariantIsPatternTests
{
    private static string Source(string body) => VariantCases.Source(body, """
        static Option<int> Next(ref int calls,bool present){calls++;return present?Option<int>.Some(7):Option<int>.None;}
        static ref readonly Option<int> Back(in Option<int> value)=>ref value;
        static int Query(in Option<Leaf> value)=>value is {IsSome:true,Value:Leaf}?7:0;
        static bool Output(out Leaf value){value=New(7);return true;}
        """);

    public static IEnumerable<object[]> Values()
    {
        yield return ["some", "var value=Option<int>.Some(7);return value is {IsSome:true,Value:var number}?number:0;", 7, 0];
        yield return ["none", "var value=Option<int>.None;return value is {IsSome:true,Value:>0}?0:7;", 7, 0];
        yield return ["negative_status", "var value=Option<int>.Some(7);return value is {Value:var number,IsNone:false}?number:0;", 7, 0];
        yield return ["error_range", "var value=Result<bool,int>.Err(-70000);return value is {IsErr:true,Error:<-255 and var number}?-number-69993:0;", 7, 0];
        yield return ["error_negative_status", "var value=Result<int,bool>.Err(false);return value is {IsOk:false,Error:false}?7:0;", 7, 0];
        yield return ["inactive_error", "var value=Result<int,bool>.Ok(7);return value is {IsErr:true,Error:true or false}?0:value.Unwrap();", 7, 0];
        yield return ["logic", "var value=Result<bool,int>.Err(7);return value is not {IsOk:true} and {IsErr:true,Error:not(<0 or >9) and not 5}?7:0;", 7, 0];
        yield return ["negated_capture", "var value=Result<bool,int>.Err(7);if(value is not {IsErr:true,Error:int number and >0})return 0;return number;", 7, 0];
        yield return ["short_circuit", "var value=Option<int>.Some(7);if(!(value is {IsSome:true,Value:var number}) || number<0)return 0;return number;", 7, 0];
        yield return ["bool_equality", "var value=Option<int>.Some(7);if((value is {IsSome:true,Value:var number})==true)return number;return 0;", 7, 0];
        yield return ["snapshot", "var value=Option<int>.Some(7);return value is {IsSome:true,Value:var number} && (value=Option<int>.Some(8)).IsSome?number+value.Unwrap():0;", 15, 0];
        yield return ["once", "int calls=0;bool found=Next(ref calls,true) is {IsSome:true,Value:var number} && number==7;return found?calls+6:0;", 7, 0];
        yield return ["once_none", "int calls=0;bool found=Next(ref calls,false) is not {IsSome:true,Value:>0};return found?calls+6:0;", 7, 0];
        yield return ["whole_copy", "var value=Option<int>.Some(7);bool found=value is var whole;return found?whole.Unwrap():0;", 7, 0];
        yield return ["whole_none", "var value=Option<int>.None;if(value is var whole){}return whole.IsNone?7:0;", 7, 0];
        yield return ["whole_result", "var value=Result<bool,int>.Err(7);if(value is Result<bool,int> whole){}return whole.UnwrapErr();", 7, 0];
        yield return ["whole_type", "var value=Find(7);bool found=value is Option<Leaf>;return found?value.Unwrap().Value:0;", 7, 1];
        yield return ["qualified_type", "var value=Result<int,bool>.Ok(7);return value is Sharpest.Result<int,bool>?value.Unwrap():0;", 7, 0];
        yield return ["typed_properties", "var value=Option<int>.Some(7);return value is Option<int>{IsSome:true,Value:int number}?number:0;", 7, 0];
        yield return ["whole_payload", "var value=Result<int,bool>.Ok(3);return value is {IsOk:true,Value:var number} whole?number+whole.Unwrap():0;", 6, 0];
        yield return ["copy_struct", "var value=Option<Numbers>.Some(new(){First=3,Second=4});if(value is {IsSome:true,Value:Numbers pair}){pair.First=9;return value.Unwrap().First+value.Unwrap().Second;}return 0;", 7, 0];
        yield return ["error_struct", "var value=Result<bool,Numbers>.Err(new(){First=3,Second=4});return value is {IsErr:true,Error:var pair}?pair.First+pair.Second:0;", 7, 0];
        yield return ["bool_niche", "var missing=Option<bool>.None;var yes=Option<bool>.Some(true);var no=Option<bool>.Some(false);return missing is {IsNone:true} && yes is {IsSome:true,Value:var flag} && flag && no is {IsSome:true,Value:false}?7:0;", 7, 0];
        yield return ["small_types", "var small=Option<byte>.Some(7);var ch=Result<bool,char>.Err('A');return small is {IsSome:true,Value:>0 and byte number} && ch is {IsErr:true,Error:>='A' and <='Z'}?number:0;", 7, 0];
        yield return ["loop", "var value=Option<int>.Some(0);int total=0;while(value is {IsSome:true,Value:var number} && number<3){total+=number;value=Option<int>.Some(number+1);}return total;", 3, 0];
        yield return ["guard", "int value=0;return 7 switch{7 when Next(ref value,true) is {IsSome:true,Value:var number}=>number,_=>0};", 7, 0];
        yield return ["conditional_ref", "var value=Option<int>.Some(7);int other=0;ref int alias=ref(value is {IsSome:true,Value:var number}?ref number:ref other);return alias;", 7, 0];
        yield return ["borrowed", "var value=Option<int>.Some(7);return Back(in value) is {IsSome:true,Value:var number}?number:0;", 7, 0];
        yield return ["owned_query", "var value=Find(7);bool found=value is {IsSome:true,Value:Leaf} && value is not {IsNone:true};return found?value.Unwrap().Value:0;", 7, 1];
        yield return ["owned_discard", "var value=Find(7);bool found=value is {IsSome:true,Value:Leaf _} && value is var _ && value is {};return found?value.Unwrap().Value:0;", 7, 1];
        yield return ["owned_error", "var value=Result<int,Leaf>.Err(New(7));bool found=value is {IsErr:true,Error:Leaf};return found?value.UnwrapErr().Value:0;", 7, 1];
        yield return ["copy_in_owning_variant", "var value=Result<Leaf,int>.Err(7);return value is {IsErr:true,Error:var number}?number:0;", 7, 0];
        yield return ["borrowed_owner", "var value=Find(7);int number=Query(in value);return number+value.Unwrap().Value;", 14, 1];
        yield return ["temporary_true", "if(Find(7) is {IsSome:true,Value:Leaf}){Leaf next=New(7);return next.Value;}return 0;", 7, 2];
        yield return ["temporary_false", "if(Find(7) is {IsNone:true})return 0;Leaf next=New(7);return next.Value;", 7, 2];
        yield return ["short_circuit_owner", "if(Option<int>.None is {IsSome:true,Value:var number} && Output(out var leaf))return leaf.Value+number;return 7;", 7, 0];
        yield return ["owned_output", "if(Option<int>.Some(7) is {IsSome:true,Value:var number} && Output(out var leaf))return leaf.Value+number;return 0;", 14, 1];
    }

    [Theory]
    [MemberData(nameof(Values))]
    public void Query_captures_and_resources_match_csharp(string name, string body, int expected, int allocations)
    {
        _ = name;
        var source = Source(body);
        Assert.Equal(expected, CSharpDifferentialTests.ExecuteCSharp(source, VariantPatternCases.Adapter));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(expected, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
    }

    [Theory]
    [InlineData("var value=Find(7);return value is {IsSome:true,Value:var leaf}?7:0;", "SHP3029")]
    [InlineData("var value=Find(7);return value is var whole?7:0;", "SHP3029")]
    [InlineData("var value=Result<int,Leaf>.Err(New(7));return value is {IsErr:true,Error:Leaf leaf}?7:0;", "SHP3029")]
    [InlineData("var value=Result<Leaf,int>.Err(7);return value is {IsErr:true,Error:var number} whole?number:0;", "SHP3029")]
    [InlineData("var value=Option<int>.Some(7);bool found=value is {IsSome:true,Value:var number};return number;", "SHP2001")]
    [InlineData("var value=Option<int>.None;if(value is {IsSome:true,Value:var number})return 0;return number;", "SHP2001")]
    [InlineData("var value=Option<int>.Some(7);while(value is {IsSome:true,Value:var number}){break;}return number;", "SHP1002")]
    [InlineData("var value=Option<int>.Some(7);int number=0;return value is {IsSome:true,Value:var number}?number:0;", "SHP1003")]
    [InlineData("var value=Option<int>.Some(7);return value is {Value:var number}?number:0;", "SHP3023")]
    [InlineData("var value=Option<int>.Some(7);return value is {IsNone:true,Value:var number}?number:0;", "SHP3023")]
    [InlineData("var value=Result<int,bool>.Ok(7);return value is {IsErr:true,Value:var number}?number:0;", "SHP3023")]
    [InlineData("var value=Option<int>.Some(7);return value is {IsOk:true}?7:0;", "SHP3023")]
    [InlineData("var value=Option<int>.Some(7);return value is {IsSome:true,Value:byte number}?number:0;", "SHP3020")]
    [InlineData("var value=Option<int>.Some(7);return value is Option<byte>?7:0;", "SHP3023")]
    [InlineData("var value=Option<int>.Some(7);return value is {IsSome:true,IsNone:true}?7:0;", "SHP3022")]
    [InlineData("var value=Result<bool,int>.Ok(true);return value is not({IsOk:true} or {IsErr:true})?7:0;", "SHP3022")]
    [InlineData("var value=Option<int>.Some(7);return value is {IsSome:true,Value:var number} or {IsNone:true}?7:0;", "SHP3020")]
    [InlineData("Option<int> value;return value is {}?7:0;", "SHP2001")]
    [InlineData("var value=Find(7);var moved=value;return value is {IsSome:true}?7:0;", "OWN2001")]
    [InlineData("var value=Option<int>.Some(7);ref Option<int> alias=ref value;bool found=value is {IsSome:true};return found?alias.Unwrap():0;", "OWN2002")]
    [InlineData("return Back(Option<int>.Some(7)) is {IsSome:true,Value:var number}?number:0;", "SHP3010")]
    [InlineData("switch(7){case 7:if(Option<int>.Some(7) is {IsSome:true,Value:var number})return number;break;}return 0;", "SHP3025")]
    public void Owning_captures_invalid_flow_and_unsafe_sources_are_rejected(string body, string code)
    {
        var compilation = FrontendTests.Compile(Source(body));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
    }

    [Fact]
    public void Query_temporaries_end_before_either_branch_body()
    {
        foreach (var name in new[] { "temporary_true", "temporary_false" })
        {
            var row = Values().Single(row => (string)row[0] == name);
            var compilation = FrontendTests.Compile(Source((string)row[1]));
            Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
            Assert.Equal(["allocate:Leaf#1", "drop:Leaf#1", "allocate:Leaf#2", "drop:Leaf#2"], compilation.InterpretWithResources().Events);
        }
    }

    public static IEnumerable<object[]> NativeValues() => Values()
        .Where(row => (string)row[0] is "error_range" or "bool_niche" or "owned_error" or "whole_result" or "temporary_false")
        .SelectMany(row => new[] { row.Append(false).ToArray(), row.Append(true).ToArray() });

    [WindowsTheory]
    [MemberData(nameof(NativeValues))]
    public async Task Native_queries_preserve_values(string name, string body, int expected, int allocations, bool optimize)
    {
        _ = allocations;
        var compilation = FrontendTests.Compile(Source(body));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name+".exe"), optimize);
        Assert.Equal(expected, (await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(10))).ExitCode);
    }
}

using System.Reflection;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class DiscardAssignmentTests
{
    private static string Source(string body, string methods = "", string types = "", string imports = "") => $$"""
        using System;
        using System.Collections.Generic;
        {{imports}}
        class Leaf { public int Value; }
        struct Owner { public Leaf Child; public int Tag; }
        {{types}}
        static class Program
        {
            static Leaf Make(int value) => new Leaf { Value = value };
            static int Mark(ref int trace,int digit) { trace=trace*10+digit;return digit; }
            {{methods}}
            public static int Main() { {{body}} }
        }
        """;

    public static IEnumerable<object[]> Values()
    {
        static object[] Case(string name, string body, int allocations = 0, string methods = "", string types = "", string imports = "") =>
            [name, Source(body, methods, types, imports), allocations];
        yield return Case("scalar", "_=1;_=true;_=(byte)2;_='a';return 7;");
        yield return Case("result_type", "var value=(_=(byte)7);return Select(value);", methods: "static int Select(byte value)=>value;static int Select(int value)=>0;");
        yield return Case("snapshot", "int n=3;return (_=n)+(n=4);");
        yield return Case("nested_result", "return (_=(_=7));");
        yield return Case("evaluation_once", "int trace=0;int result=(_=Mark(ref trace,7));return trace==7?result:0;");
        yield return Case("argument_order", "int trace=0;int result=Sum(_=Mark(ref trace,3),_=Mark(ref trace,4));return trace==34?result:0;", methods: "static int Sum(int left,int right)=>left+right;");
        yield return Case("right_side_assignment", "int n=0;_=(n=7);return n;");
        yield return Case("loop", "int total=0;for(_=0;total<7;_=total++){}return total;");
        yield return Case("existing_local", "int _=1;_=7;return _;");
        yield return Case("uninitialized_local", "int _;_=7;return _;");
        yield return Case("escaped_existing_local", "int @_ = 1;_=7;return @_;");
        yield return Case("existing_parameter", "return Run(1);", methods: "static int Run(int _){_=7;return _;}");
        yield return Case("field", "Holder h=new();return h.Run();", 1, types: "class Holder{public int _;public int Run(){_=7;return _;}}");
        yield return Case("instance_property", "Holder h=new();return h.Run();", 1, types: "class Holder{public int _{get;set;}public int Run(){_=7;return _;}}");
        yield return Case("scope", "int result=0;{int _=1;_=7;result=_;}_=3;return result;");
        yield return Case("branch", "int trace=0;_=true?Mark(ref trace,7):Mark(ref trace,1);return trace;");
        yield return Case("tuple", "_=((byte)1,true);return 7;");
        yield return Case("nullable", "int? value=7;_=value;return value??0;");
        yield return Case("delegate", "Func<int> read=static()=>7;_=read;return read();");
        yield return Case("typed_lambda", "_=(Func<int,int>)((int value)=>value+1);return 7;");
        yield return Case("void_lambda", "Action run=()=>_=7;run();return 7;");
        yield return Case("temporary_owner", "_=Make(1);return 7;", 1);
        yield return Case("move_owner", "Leaf value=Make(1);_=value;return 7;", 1);
        yield return Case("returned_owner", "Leaf value=(_=Make(7));return value.Value;", 1);
        yield return Case("generic_owner", "Leaf value=Pass(Make(7));return value.Value;", 1, "static T Pass<T>(T value)=>_=value;");
        yield return Case("owned_struct", "Owner value=new(){Child=Make(1),Tag=7};_=value;return 7;", 1);
        yield return Case("partial_move", "Owner value=new(){Child=Make(1),Tag=7};_=value.Child;return value.Tag;", 1);
        yield return Case("array", "_=new (Leaf,int)[]{(Make(1),0)};return 7;", 2);
        yield return Case("renamed_array", "_=((Leaf child,int tag)[])new (Leaf,int)[]{(Make(1),0)};return 7;", 2);
        yield return Case("owned_assignment_retained", "Leaf value=Make(1);_=(value=Make(7));return value.Value;", 2);
        yield return Case("owned_deconstruction_retained", "Leaf left=Make(1);Leaf right=Make(2);_=((left,right)=(Make(3),Make(4)));return left.Value+right.Value;", 4);
        yield return Case("temporary_span", "int[] data={1};_=data.AsSpan();data[0]=7;return data[0];", 1);
        yield return Case("span_result", "int[] data={1};Span<int> view=(_=data.AsSpan());view[0]=7;return data[0];", 1);
        yield return Case("span_return", "int[] data={7};Span<int> view=Pass(data);return view[0];", 1, "static Span<int> Pass(Span<int> value)=>_=value;");
        yield return Case("empty_span", "_=Span<int>.Empty;return 7;");
        yield return Case("borrowed_owner_result", "Leaf value=Make(7);_=Get(ref value);return value.Value;", 1, "static ref Leaf Get(ref Leaf value)=>ref value;");
    }

    [Theory] [MemberData(nameof(Values))]
    public void Results_effects_names_and_resources_match_fixed_csharp(string name, string source, int allocations)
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
    [InlineData("_=null;return 0;", "", "")]
    [InlineData("_=default;return 0;", "", "")]
    [InlineData("_=new();return 0;", "", "")]
    [InlineData("_=(int value)=>value+1;return 0;", "", "")]
    [InlineData("_=[];return 0;", "", "")]
    [InlineData("_=Nothing();return 0;", "static void Nothing(){}", "")]
    [InlineData("_=1;return _;", "", "")]
    [InlineData("@_=7;return 0;", "", "")]
    [InlineData("(_)=7;return 0;", "", "")]
    [InlineData("_+=7;return 0;", "", "")]
    [InlineData("_=1;int _=7;return _;", "", "")]
    [InlineData("_=1;return 0;", "static void _(){}", "")]
    [InlineData("void _(){}_=1;return 0;", "", "")]
    [InlineData("_=1;return 0;", "class _{}", "")]
    [InlineData("const int _=0;_=7;return _;", "", "")]
    [InlineData("_=7;return 0;", "const int _=0;", "")]
    [InlineData("_=7;return 0;", "static int _=>7;", "")]
    [InlineData("_=7;return 0;", "", "using static Globals;")]
    [InlineData("_=7;return 0;", "", "using _ = Leaf;")]
    [InlineData("_=7;return 0;", "", "using _ = System;")]
    public void Invalid_targets_and_values_are_rejected(string body, string methods, string imports)
    {
        var compilation = FrontendTests.Compile(Source(body, methods, types: "static class Globals{public static int _=>7;}", imports: imports));
        Assert.False(compilation.Success);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("Leaf value=Make(1);_=value;return value.Value;", "", "OWN2001")]
    [InlineData("Leaf[] data={Make(1)};_=data[0];return 0;", "", "SHP3014")]
    [InlineData("Leaf value=Make(1);ref readonly Leaf alias=ref value;_=alias;return 0;", "", "OWN2003")]
    [InlineData("int[] data={7};ReadOnlySpan<int> view=data;_=data;return view[0];", "", "OWN2002")]
    [InlineData("return 0;", "static Span<int> Bad(){int[] data={7};return _=data.AsSpan();}", "SHP3010")]
    [InlineData("Span<int> view=(_=new int[1]).AsSpan();return view[0];", "", "SHP3013")]
    [InlineData("int value=1;Use(ref (_=value));return 0;", "static void Use(ref int value){}", "SHP3004")]
    public void Discard_does_not_bypass_moves_borrows_or_escape_checks(string body, string methods, string code)
    {
        var compilation = FrontendTests.Compile(Source(body, methods));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
    }

    [Fact]
    public void Moved_value_is_dropped_at_the_full_expression_boundary()
    {
        var compilation = FrontendTests.Compile(Source("Leaf value=Make(1);_=value;Leaf next=Make(7);return next.Value;"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(new[] { "allocate:Leaf#1", "drop:Leaf#1", "allocate:Leaf#2", "drop:Leaf#2" }, result.Events);
    }

    [Fact]
    public void Discard_still_evaluates_a_panicking_value()
    {
        var source = Source("int zero=0;_=Divide(zero);return 0;", "static int Divide(int value)=>1/value;");
        var error = Assert.Throws<TargetInvocationException>(() => CSharpDifferentialTests.ExecuteCSharp(source));
        Assert.IsType<DivideByZeroException>(error.InnerException);
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Throws<SharpestPanicException>(() => compilation.Interpret());
    }

    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Native_discard_preserves_effects_and_checks(bool panic)
    {
        var source = panic ? Source("int zero=0;_=Divide(zero);return 1;", "static int Divide(int value)=>1/value;") : Source("""
            int trace=0;_=Sum(_=Mark(ref trace,3),_=Mark(ref trace,4));if(trace!=34)return 1;
            _=Make(1);Leaf value=Make(2);_=(value=Make(7));if(value.Value!=7)return 2;
            Leaf left=Make(1);Leaf right=Make(2);_=((left,right)=(Make(3),Make(4)));
            int[] data={1};Span<int> view=(_=data.AsSpan());view[0]=left.Value+right.Value;
            _=((Leaf child,int tag)[])new (Leaf,int)[]{(Make(1),0)};
            return data[0];
            """, "static int Sum(int a,int b)=>a+b;");
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "discard.exe"), optimize: true);
        Assert.Equal(panic ? 70 : 7, (await ProcessRunner.RunAsync(build.ExecutablePath, [], timeout: TimeSpan.FromSeconds(10))).ExitCode);
    }
}

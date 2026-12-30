using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class DoWhileTests
{
    private static string Source(string body, string methods = "") => """
        using System;
        class Leaf { public int Value; }
        static class Program {
            static Leaf New(int value) => new Leaf { Value=value };
            static void Take(Leaf value) { }
            static bool Test() => true;
            static bool Output(int n, out int value) { value=n; return true; }
            static bool Next(int n, out Leaf value) { value=New(n); return true; }
            static bool Trap() { int zero=0; return 1/zero==0; }
            static ref readonly Leaf Pick(in Leaf value) { do { return ref value; } while(false); }
            static int Main() {
        """ + body + "}" + methods + "}";

    public static IEnumerable<object[]> Values()
    {
        yield return ["first_body", "int n=0; do n++; while(false); return n;", 1, 0];
        yield return ["assigned_body", "int n; do { n=7; } while(n<0); return n;", 7, 0];
        yield return ["continue_condition", "int n=0,checks=0; do { n++; if(n<3) continue; n+=10; } while(++checks<3); return n*10+checks;", 133, 0];
        yield return ["break_skips_condition", "int n=0; do { n=7; break; } while(++n<100); return n;", 7, 0];
        yield return ["return_skips_condition", "do { return 7; } while(Trap());", 7, 0];
        yield return ["nested_controls", "int i=0,n=0; do { i++; switch(i) { case 2: continue; default: break; } for(int j=0;j<3;j++) { if(j==1) continue; if(j==2) break; n+=i; } } while(i<3); return n;", 4, 0];
        yield return ["condition_output_scope", "int n=0; switch(1) { default: do { n++; } while(Output(n,out var value)&&value<3); break; } return n;", 3, 0];
        yield return ["owned_body", "int n=0,sum=0; do { Leaf value=New(++n); sum+=value.Value; if(n==1) continue; break; } while(n<4); return sum;", 3, 2];
        yield return ["owned_condition_output", "int n=0; do { n++; } while(Next(n,out var value)&&value.Value<3); return n;", 3, 3];
        yield return ["borrowed_return", "Leaf value=New(7); return Pick(in value).Value;", 7, 1];
        yield return ["assigned_break", "int value; do { value=7; break; } while(Test()); return value;", 7, 0];
        yield return ["short_circuit_condition", "int n=0; do { n++; } while(false&&Trap()); return n;", 1, 0];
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
    [InlineData("do {} while(1); return 0;", "SHP1004")]
    [InlineData("int value; do { if(Test()) break; value=7; } while(false); return value;", "SHP2001")]
    [InlineData("int value; do { if(Test()) continue; value=7; } while(value>0); return 0;", "SHP2001")]
    [InlineData("Leaf value=New(1); do { Take(value); } while(Test()); return 0;", "OWN2001")]
    [InlineData("Leaf value=New(1); do { ref Leaf alias=ref value; Take(value); if(alias.Value==0) break; } while(false); return 0;", "OWN2002")]
    [InlineData("do { int local=1; } while(local==1); return 0;", "SHP1002")]
    [InlineData("do {} while(Output(1,out var value)); return value;", "SHP1002")]
    [InlineData("do { int n=value; } while(Output(1,out var value)); return 0;", "SHP1002")]
    public void Invalid_flow_and_ownership_are_rejected(string body, string code)
    {
        var compilation = FrontendTests.Compile(Source(body));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == code);
    }

    [Fact]
    public void Loop_body_borrowed_returns_and_unused_templates_are_checked()
    {
        var escaped = FrontendTests.Compile(Source("return 0;", """
            static ReadOnlySpan<int> Bad() {
                int[] values={1}; do { return values.AsSpan(); } while(false);
            }
            """));
        Assert.Contains(escaped.Diagnostics, d => d.Code == "SHP3010");
        var moved = FrontendTests.Compile(Source("return 0;", """
            static T Bad<T>(T value) { do { T moved=value; } while(Test()); return value; }
            """));
        Assert.Contains(moved.Diagnostics, d => d.Code == "OWN2001");
    }

    [Fact]
    public void Body_cleanup_precedes_condition_and_break_skips_condition_temporaries()
    {
        var compilation = FrontendTests.Compile(Source("""
            int n=0;
            do { Leaf value=New(++n); if(n==1) continue; break; } while(New(n).Value<3);
            return n;
            """));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(2, result.ExitCode);
        Assert.Equal(["allocate:Leaf#1", "drop:Leaf#1", "allocate:Leaf#2", "drop:Leaf#2",
            "allocate:Leaf#3", "drop:Leaf#3"], result.Events);
    }

    [Fact]
    public void Infinite_loop_respects_interpreter_step_limit()
    {
        var compilation = FrontendTests.Compile(Source("do {} while(true);"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Throws<SharpestPanicException>(() => compilation.Interpret(stepLimit: 100));
    }

    public static IEnumerable<object[]> NativeValues() => Values()
        .Where(row => (string)row[0] is "assigned_body" or "continue_condition" or "owned_condition_output" or "borrowed_return")
        .SelectMany(row => new[] { row.Append(false).ToArray(), row.Append(true).ToArray() });

    [WindowsTheory]
    [MemberData(nameof(NativeValues))]
    public async Task Native_loops_match_reference(string name, string body, int expected, int allocations, bool optimize)
    {
        _ = allocations;
        var compilation = FrontendTests.Compile(Source(body));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name+".exe"), optimize);
        var result = await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(10));
        Assert.Equal(expected, result.ExitCode);
    }
}

using Xunit;

namespace Sharpest.Compiler.Tests;

// Copied into the isolated candidate workspace, not production tests.
public sealed class ListAddColdGrowthCandidateTests
{
    [Fact]
    public void Add_outlines_only_growth_and_keeps_the_count_update_after_initialization()
    {
        var compilation = FrontendTests.Compile("""
            using System.Collections.Generic;
            static class Program {
                public static int Main() {
                    List<int> values=new(1);
                    values.Add(7); values.Add(11);
                    return values.Capacity;
                }
            }
            """);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(2, compilation.Interpret());
        var ir = compilation.EmitLlvm();
        var start = ir.IndexOf("define internal void @sharpest_list_grow", StringComparison.Ordinal);
        var end = ir.IndexOf("\n}", start, StringComparison.Ordinal);
        var helper = ir[start..end];
        Assert.Contains("noinline cold", helper);
        Assert.Contains("2147483647", helper);
        Assert.Contains("i32 4", helper);
        Assert.DoesNotContain("%next =", helper);
        var addStart = ir.IndexOf("define internal void @sharpest_list_add", StringComparison.Ordinal);
        var addEnd = ir.IndexOf("\n}", addStart, StringComparison.Ordinal);
        var add = ir[addStart..addEnd];
        Assert.Contains("call void @sharpest_list_grow", add);
        Assert.DoesNotContain("call ptr @sharpest_realloc", add);
        Assert.True(add.IndexOf("store i32 %value", StringComparison.Ordinal)
            < add.IndexOf("%next = add nuw nsw", StringComparison.Ordinal));
        Assert.DoesNotContain("range(i32", ir);
    }
}

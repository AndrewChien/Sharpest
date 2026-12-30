using Xunit;

namespace Sharpest.Compiler.Tests;

// Copied into the isolated split-growth compiler checkout.
public sealed class ListAddSplitGrowthCandidateTests
{
    [Fact]
    public void Growth_receives_only_storage_and_capacity_and_returns_both_by_value()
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
        var start = ir.IndexOf("define internal { ptr, i32 } @sharpest_list_grow", StringComparison.Ordinal);
        Assert.True(start >= 0);
        var helper = ir[start..ir.IndexOf("\n}", start, StringComparison.Ordinal)];
        Assert.Contains("(ptr %data, i32 %capacity) noinline cold", helper);
        Assert.Contains("%limit = icmp eq i32 %capacity, 2147483647", helper);
        Assert.Contains("ret { ptr, i32 } %pair", helper);
        Assert.DoesNotContain("%count", helper);
        Assert.DoesNotContain("%list", helper);
        Assert.DoesNotContain("load ", helper);
        Assert.DoesNotContain("store ", helper);
        var addStart = ir.IndexOf("define internal void @sharpest_list_add", StringComparison.Ordinal);
        var add = ir[addStart..ir.IndexOf("\n}", addStart, StringComparison.Ordinal)];
        Assert.Contains("%grown_pair = call { ptr, i32 } @sharpest_list_grow", add);
        Assert.Contains("store %sharpest.list %resized, ptr %list", add);
        Assert.Contains("[ %allocation, %grow ]", add);
        Assert.True(add.IndexOf("store i32 %value", StringComparison.Ordinal) >= 0);
        Assert.True(add.IndexOf("store i32 %value", StringComparison.Ordinal)
            < add.IndexOf("%next = add nuw nsw", StringComparison.Ordinal));
        Assert.DoesNotContain("range(i32", ir);
    }
}

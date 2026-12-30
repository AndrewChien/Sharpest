using Xunit;

namespace Sharpest.Compiler.Tests;

// Copied into an isolated compiler checkout; never included in production tests.
public sealed class SequenceLengthRangeCandidateTests
{
    private const string Source = """
        using System;
        using System.Collections.Generic;
        public static class Api {
            static int ArrayLength(in int[] values) => values.Length;
            static int ListLength(in List<int> values) => values.Count;
            static int SpanLength(ReadOnlySpan<int> values) => values.Length;
            public static int Main() {
                int[] array=new int[0];
                List<int> list=new();
                return ArrayLength(in array)+ListLength(in list)+SpanLength(ReadOnlySpan<int>.Empty);
            }
        }
        """;

    [Fact]
    public void Range_facts_cover_only_internal_split_sequence_lengths()
    {
        var compilation = FrontendTests.Compile(Source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var ir = compilation.EmitLlvm();
        foreach (var name in new[] { "ArrayLength", "ListLength" })
        {
            var function = compilation.Lir!.Functions.Single(f => f.Symbol.Name == name).Symbol;
            var header = Assert.Single(ir.Split('\n'), line => line.StartsWith("define internal ") && line.Contains($"@s{function.Id}("));
            Assert.Contains("i32 range(i32 0, -2147483648)", header);
        }
        var span = compilation.Lir!.Functions.Single(f => f.Symbol.Name == "SpanLength").Symbol;
        var spanHeader = Assert.Single(ir.Split('\n'), line => line.StartsWith("define internal ") && line.Contains($"@s{span.Id}("));
        Assert.Contains("%sharpest.array %a0", spanHeader);
        Assert.DoesNotContain("range(", spanHeader);
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Empty_sequences_keep_their_value_and_negative_constructors_still_panic(bool optimize)
    {
        var compilation = FrontendTests.Compile(Source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(0, compilation.Interpret());
        using var directory = new TestDirectory();
        var executable = Path.Combine(directory.Path, "empty.exe");
        var build = await NativeBuild.BuildAsync(compilation, executable, optimize);
        Assert.Equal(0, (await ProcessRunner.RunAsync(build.ExecutablePath, [])).ExitCode);

        foreach (var source in new[] {
            Source.Replace("int[] array=new int[0];", "int[] array=new int[-1];")
                .Replace("return ArrayLength(in array)+ListLength(in list)+SpanLength(ReadOnlySpan<int>.Empty);", "return array.Length;"),
            Source.Replace("List<int> list=new();", "List<int> list=new(-1);")
                .Replace("return ArrayLength(in array)+ListLength(in list)+SpanLength(ReadOnlySpan<int>.Empty);", "return list.Count;") })
        {
            var negative = FrontendTests.Compile(source);
            Assert.True(negative.Success, string.Join("\n", negative.Diagnostics));
            using var panicDirectory = new TestDirectory();
            var panic = await NativeBuild.BuildAsync(negative, Path.Combine(panicDirectory.Path, "negative.exe"), optimize);
            Assert.Equal(70, (await ProcessRunner.RunAsync(panic.ExecutablePath, [])).ExitCode);
        }
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Maximum_zero_sized_array_length_and_list_capacity_remain_valid(bool optimize)
    {
        var compilation = FrontendTests.Compile("""
            using System.Collections.Generic;
            struct Empty {}
            static class Program {
                static int Length(in Empty[] values) => values.Length;
                static int Capacity(in List<Empty> values) => values.Capacity;
                static int Negative(int value) => value;
                public static int Main() {
                    Empty[] array=new Empty[2147483647];
                    List<Empty> list=new(2147483647);
                    return Length(in array)==2147483647 && Capacity(in list)==2147483647
                        && Negative(-2147483648)==-2147483648 ? 0 : 1;
                }
            }
            """);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "maximum.exe"), optimize);
        Assert.Equal(0, (await ProcessRunner.RunAsync(build.ExecutablePath, [])).ExitCode);
    }
}

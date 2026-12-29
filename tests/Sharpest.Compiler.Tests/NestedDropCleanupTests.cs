using System.Runtime.InteropServices;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class NestedDropCleanupTests
{
    [WindowsTheory]
    [InlineData(false, false)] [InlineData(false, true)]
    [InlineData(true, false)] [InlineData(true, true)]
    public async Task Invariant_single_or_nested_paths_preserve_values_and_cleanup(bool optimize, bool owned)
    {
        var source = Source(owned);
        var compilation = Compilation.CreateLibrary(new SourceFile("nested-cleanup.sp", source));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildLibraryAsync(compilation, Path.Combine(directory.Path, "nested.dll"), [new("run", "Api.Run")], optimize);
        var module = NativeLibrary.Load(build.LibraryPath);
        try
        {
            var run = Marshal.GetDelegateForFunctionPointer<Kernel>(NativeLibrary.GetExport(module, "run"));
            foreach (var width in new[] { int.MinValue, -1, 0, 1, 2, 8, 9, int.MaxValue })
            foreach (var rounds in new[] { -1, 0, 1, 3, 5, int.MaxValue })
            foreach (var seed in new[] { int.MinValue, -7, 0, 13, int.MaxValue })
                Assert.Equal(Expected(width, rounds, seed), run(width, rounds, seed));
        }
        finally { NativeLibrary.Free(module); }
    }

    internal static IEnumerable<(string Source, string[] Events)> ResourceTraces()
    {
        foreach (var width in new[] { 0, 1, 2 })
        {
            var source = Source(true) + $"\npublic static class Program{{public static int Main(){{Api.Run({width},3,7);return 7;}}}}";
            yield return (source, width switch
            {
                0 => [],
                1 => ["a1:8", "a2:4", "d2", "d1"],
                _ => ["a1:16", "a2:4", "a3:4", "d2", "d3", "d1"]
            });
        }
    }

    private static int Expected(int width, int rounds, int seed)
    {
        width = Math.Clamp(width, 0, 8);
        rounds = Math.Clamp(rounds, 0, 4);
        var values = new int[width];
        for (var i = 0; i < width; i++) values[i] = unchecked(seed + i);
        var checksum = seed;
        for (var round = 0; round < rounds; round++)
        {
            if (width == 1) values[0] = unchecked(values[0] * 31 + round);
            else for (var i = 0; i < width; i++) values[i] = unchecked(values[i] * 17 + round + i);
            checksum = unchecked(checksum * 7 + round);
        }
        foreach (var value in values) checksum = unchecked(checksum + value);
        return checksum;
    }

    private static string Source(bool owned) => """
        using System.Collections.Generic;
        class Leaf { public int Value; }
        public static class Api {
            public static int Run(int width,int rounds,int seed) {
                width=width<0?0:width>8?8:width;
                rounds=rounds<0?0:rounds>4?4:rounds;
                SETUP
                int checksum=seed;
                for(int round=0;round<rounds;round++) {
                    if(width==1)values[0]VALUE=values[0]VALUE*31+round;
                    else for(int i=0;i<width;i++)values[i]VALUE=values[i]VALUE*17+round+i;
                    checksum=checksum*7+round;
                }
                for(int i=0;i<width;i++)checksum+=values[i]VALUE;
                return checksum;
            }
        }
        """.Replace("SETUP", owned
                ? "List<Leaf> values=new(width); for(int i=0;i<width;i++)values.Add(new Leaf(){Value=seed+i});"
                : "int[] values=new int[width]; for(int i=0;i<width;i++)values[i]=seed+i;")
            .Replace("VALUE", owned ? ".Value" : "");

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Kernel(int width, int rounds, int seed);
}

using System.Text.RegularExpressions;
using Xunit;

namespace Sharpest.Compiler.Tests;

[CollectionDefinition("LLVM pass environment", DisableParallelization = true)]
public sealed class LlvmPassEnvironmentCollection;

[Collection("LLVM pass environment")]
public sealed class DynamicAppendLoopTests
{
    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Mixed_module_changes_only_marked_functions_and_restores_attributes(bool optimize)
    {
        var compilation = Compilation.CreateLibrary(
            new SourceFile("copy.sp", SmallStringCopyTests.Source),
            new SourceFile("fixed.sp", File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "TestInputs/StringAppendKernels.sp"))));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var input = compilation.EmitLibraryLlvm([
            new("dynamic", "CopyKernels.Append"), new("self", "CopyKernels.Self"),
            new("fixed", "Sharpest.StringBench.AppendKernels.Append"),
            new("concat", "Sharpest.StringBench.AppendKernels.ConcatLoop")]) + """

            define i32 @keep_always(i32 %x) alwaysinline { ret i32 %x }
            define i32 @keep_noinline(i32 %x) noinline { ret i32 %x }
            define i32 @keep_optnone(i32 %x) noinline optnone { ret i32 %x }
            """;
        using var directory = new TestDirectory();
        // Isolate the append pass from the independent late nullable-drop lowering.
        input = input.Replace("allockind(\"free\")", "");
        var baseline = Emit(input, directory.Path, "baseline", optimize, "default<O2>");
        var candidate = Emit(input, directory.Path, "candidate", optimize, null);
        var before = Functions(baseline);
        var after = Functions(candidate);
        Assert.Equal(before.Keys.Order(), after.Keys.Order());
        int changed = 0;
        foreach (var (name, function) in before)
        {
            if (optimize && function.Contains("!sharpest.dynamic.append"))
            {
                if (function != after[name]) changed++;
            }
            else Assert.Equal(function, after[name]);
        }
        if (optimize) Assert.True(changed > 0, "The marked dynamic path must exercise the additional pipeline.");
        else Assert.Equal(baseline, candidate);
        Assert.Contains("alwaysinline", after["keep_always"]);
        Assert.DoesNotContain("noinline", after["keep_always"]);
        Assert.DoesNotContain("optnone", after["keep_always"]);
        Assert.Contains("noinline", after["keep_noinline"]);
        Assert.DoesNotContain("optnone", after["keep_noinline"]);
        Assert.Contains("noinline optnone", after["keep_optnone"]);
    }

    [WindowsTheory]
    [InlineData(true)]
    public void Module_without_surviving_marker_keeps_identical_object(bool optimize)
    {
        var compilation = Compilation.CreateLibrary(new SourceFile("copy.sp", SmallStringCopyTests.Source));
        Assert.True(compilation.Success);
        var input = compilation.EmitLibraryLlvm([new("self", "CopyKernels.Self")]);
        using var directory = new TestDirectory();
        // Isolate the append pass from the independent late nullable-drop lowering.
        input = input.Replace("allockind(\"free\")", "");
        var baseline = Emit(input, directory.Path, "baseline", optimize, "default<O2>");
        Assert.DoesNotContain("!sharpest.dynamic.append", baseline);
        Assert.Equal(baseline, Emit(input, directory.Path, "candidate", optimize, null));
        Assert.Equal(File.ReadAllBytes(Path.Combine(directory.Path, "baseline.obj")),
            File.ReadAllBytes(Path.Combine(directory.Path, "candidate.obj")));
    }

    private static string Emit(string input, string directory, string name, bool optimize, string? passes)
    {
        var previous = Environment.GetEnvironmentVariable("SHARPEST_LLVM_PASSES");
        var ir = Path.Combine(directory, name + ".ll");
        try
        {
            Environment.SetEnvironmentVariable("SHARPEST_LLVM_PASSES", passes);
            NativeLlvm.EmitObject(input, Path.Combine(directory, name + ".obj"), optimize, codegenIrPath: ir);
            return File.ReadAllText(ir);
        }
        finally { Environment.SetEnvironmentVariable("SHARPEST_LLVM_PASSES", previous); }
    }

    private static Dictionary<string, string> Functions(string ir)
    {
        var attributes = Regex.Matches(ir, @"^attributes #(?<id>\d+) = (?<value>.+)$", RegexOptions.Multiline)
            .ToDictionary(m => m.Groups["id"].Value, m => m.Groups["value"].Value);
        return Regex.Matches(ir, @"^define [^\n]*?@(?<name>[^ (]+)\(.*?^\}", RegexOptions.Multiline | RegexOptions.Singleline)
            .ToDictionary(m => m.Groups["name"].Value,
                m => Regex.Replace(m.Value, @"#(\d+)", a => attributes[a.Groups[1].Value]));
    }
}

using System.Text.Json;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class CommandLineCliTests
{
    private static Task<ProcessResult> Run(params string[] args) => ProcessRunner.RunAsync("dotnet",
        [Path.Combine(AppContext.BaseDirectory, "sharpest.dll"), .. args], TimeSpan.FromSeconds(15));

    private static string Input(string directory, bool project)
    {
        var source = ProjectFileTests.Write(directory, "Program.sp", CommandLineTests.Source);
        return project ? ProjectFileTests.Write(directory, "CommandLine.spproj", "<Project/>") : source;
    }

    [Theory] [InlineData(false)] [InlineData(true)]
    public async Task Interpret_forwards_all_arguments_after_separator_including_driver_option_names(bool project)
    {
        using var directory = new TestDirectory();
        var execution = await Run(["interpret", Input(directory.Path, project), "--", .. CommandLineTests.Arguments]);
        Assert.Equal(0, execution.ExitCode);
        Assert.Equal("42" + Environment.NewLine, execution.StandardOutput);
        Assert.Empty(execution.StandardError);
    }

    [Theory] [InlineData(false)] [InlineData(true)]
    public async Task Timings_before_separator_can_coexist_with_target_timings_argument(bool project)
    {
        using var directory = new TestDirectory();
        var report = Path.Combine(directory.Path, "timings.json");
        var execution = await Run(["interpret", Input(directory.Path, project), "--timings", report, "--", .. CommandLineTests.Arguments]);
        Assert.Equal(0, execution.ExitCode);
        Assert.Equal("42" + Environment.NewLine, execution.StandardOutput);
        Assert.Empty(execution.StandardError);
        using var json = JsonDocument.Parse(await File.ReadAllTextAsync(report));
        Assert.Equal("interpret", json.RootElement.GetProperty("Command").GetString());
    }

    [Theory] [InlineData("check")] [InlineData("build")] [InlineData("emit-llvm")] [InlineData("layout")] [InlineData("build-library")]
    public async Task Other_commands_reject_argument_separator(string command)
    {
        var execution = await Run(command, "unused.sp", "--", "arg");
        Assert.Equal(64, execution.ExitCode);
        Assert.Contains("只用于 run 或 interpret", execution.StandardError);
    }

    [Fact]
    public async Task Missing_timings_value_cannot_consume_separator()
    {
        using var directory = new TestDirectory();
        var execution = await Run("interpret", Input(directory.Path, false), "--timings", "--", "report.json");
        Assert.Equal(64, execution.ExitCode);
        Assert.Contains("--timings 需要", execution.StandardError);
    }

    [Theory] [InlineData(false)] [InlineData(true)]
    public async Task Empty_forwarded_list_and_existing_no_separator_call_both_work(bool separator)
    {
        using var directory = new TestDirectory();
        var input = Input(directory.Path, false);
        var execution = await Run(separator ? ["interpret", input, "--"] : ["interpret", input]);
        Assert.Equal(0, execution.ExitCode);
        Assert.Equal("9" + Environment.NewLine, execution.StandardOutput);
    }

    [WindowsTheory] [InlineData(false, "dev")] [InlineData(true, "release")]
    public async Task Native_run_forwards_arguments_for_source_and_project(bool project, string profile)
    {
        using var directory = new TestDirectory();
        var execution = await Run(["run", Input(directory.Path, project), "--profile", profile,
            "-o", Path.Combine(directory.Path, "target.exe"), "--", .. CommandLineTests.Arguments]);
        Assert.Equal(42, execution.ExitCode);
        Assert.Empty(execution.StandardError);
    }
}

using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ConsoleErrorCliTests
{
    private static Task<ProcessResult> Run(params string[] args) => ProcessRunner.RunAsync("dotnet",
        [Path.Combine(AppContext.BaseDirectory, "sharpest.dll"), .. args], TimeSpan.FromSeconds(15));

    private static string Input(string directory, bool project)
    {
        var source = ProjectFileTests.Write(directory, "Program.sp", ConsoleErrorTests.Source);
        return project ? ProjectFileTests.Write(directory, "Streams.spproj", "<Project/>") : source;
    }

    [Theory] [InlineData(false)] [InlineData(true)]
    public async Task Interpret_streams_target_error_to_stderr_and_keeps_result_line_on_stdout(bool project)
    {
        using var directory = new TestDirectory();
        var result = await Run("interpret", Input(directory.Path, project), "--timings", Path.Combine(directory.Path, "timings.json"));
        Assert.Equal(0, result.ExitCode);
        Assert.Equal(ConsoleErrorTests.ExpectedOutput + "23" + Environment.NewLine, result.StandardOutput);
        Assert.Equal(ConsoleErrorTests.ExpectedError, result.StandardError);
        Assert.True(File.Exists(Path.Combine(directory.Path, "timings.json")));
    }

    [WindowsTheory] [InlineData("release")]
    public async Task Native_run_forwards_error_without_mixing_it_with_the_build_banner(string profile)
    {
        using var directory = new TestDirectory();
        var result = await Run("run", Input(directory.Path, true), "--profile", profile, "-o", Path.Combine(directory.Path, "streams.exe"));
        Assert.Equal(23, result.ExitCode);
        Assert.Contains("已生成", result.StandardOutput);
        Assert.EndsWith(ConsoleErrorTests.ExpectedOutput, result.StandardOutput);
        Assert.Equal(ConsoleErrorTests.ExpectedError, result.StandardError);
    }
}

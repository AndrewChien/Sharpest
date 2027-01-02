using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ConsoleOutputCliTests
{
    private static Task<ProcessResult> Run(params string[] args) => ProcessRunner.RunAsync("dotnet",
        [Path.Combine(AppContext.BaseDirectory, "sharpest.dll"), .. args], TimeSpan.FromSeconds(15));

    private static string Input(string directory, bool project)
    {
        var source = ProjectFileTests.Write(directory, "Program.sp", ConsoleOutputTests.Source);
        return project ? ProjectFileTests.Write(directory, "Output.spproj", "<Project/>") : source;
    }

    [Theory] [InlineData(false)] [InlineData(true)]
    public async Task Interpret_streams_program_output_before_the_existing_result_line(bool project)
    {
        using var directory = new TestDirectory();
        var execution = await Run("interpret", Input(directory.Path, project));
        Assert.Equal(0, execution.ExitCode);
        Assert.Equal(ConsoleOutputTests.Expected + "23" + Environment.NewLine, execution.StandardOutput);
        Assert.Empty(execution.StandardError);
    }

    [Theory] [InlineData(false)] [InlineData(true)]
    public async Task Interpret_combines_output_with_forwarded_arguments_and_separate_timings(bool project)
    {
        using var directory = new TestDirectory();
        var execution = await Run("interpret", Input(directory.Path, project), "--timings", Path.Combine(directory.Path, "timings.json"), "--", "--timings");
        Assert.Equal(0, execution.ExitCode);
        Assert.Equal(ConsoleOutputTests.Expected.Replace("中😀", "--timings") + "23" + Environment.NewLine, execution.StandardOutput);
        Assert.Empty(execution.StandardError);
        Assert.True(File.Exists(Path.Combine(directory.Path, "timings.json")));
    }

    [WindowsTheory] [InlineData(28591)]
    public async Task Process_capture_allows_an_explicit_encoding_for_other_tools(int codePage)
    {
        var result = await ProcessRunner.RunAsync("powershell.exe",
            ["-NoLogo", "-NoProfile", "-NonInteractive", "-Command",
                "[Console]::OutputEncoding = [Text.Encoding]::GetEncoding(28591); [Console]::Write('café'); [Console]::Error.Write('été')"],
            TimeSpan.FromSeconds(10), outputEncoding: System.Text.Encoding.GetEncoding(codePage));
        Assert.Equal(0, result.ExitCode);
        Assert.Equal("café", result.StandardOutput);
        Assert.Equal("été", result.StandardError);
    }

    [WindowsTheory] [InlineData("release")]
    public async Task Native_run_preserves_the_build_banner_and_target_output(string profile)
    {
        using var directory = new TestDirectory();
        var execution = await Run("run", Input(directory.Path, true), "--profile", profile, "-o", Path.Combine(directory.Path, "output.exe"));
        Assert.Equal(23, execution.ExitCode);
        Assert.Contains("已生成", execution.StandardOutput);
        Assert.EndsWith(ConsoleOutputTests.Expected, execution.StandardOutput);
        Assert.Empty(execution.StandardError);
    }
}

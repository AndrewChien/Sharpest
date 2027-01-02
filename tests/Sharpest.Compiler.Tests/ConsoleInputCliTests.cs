using System.Text;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ConsoleInputCliTests
{
    [Fact]
    public async Task Interpret_rejects_malformed_redirected_utf8_with_panic_exit()
    {
        using var directory = new TestDirectory();
        var path = ProjectFileTests.Write(directory.Path, "Program.sp", ConsoleInputTests.Source);
        var result = await ConsoleInputTests.RunWithInput("dotnet",
            [Path.Combine(AppContext.BaseDirectory, "sharpest.dll"), "interpret", path], [0x80]);
        Assert.Equal(70, result.ExitCode);
        Assert.Empty(result.StandardOutput);
        Assert.Contains("panic:", result.StandardError);
    }

    [Theory] [InlineData(false)] [InlineData(true)]
    public async Task Interpret_reads_redirected_utf8_for_source_and_project(bool project)
    {
        using var directory = new TestDirectory();
        var path = ProjectFileTests.Write(directory.Path, "Program.sp", ConsoleInputTests.Source);
        if (project) path = ProjectFileTests.Write(directory.Path, "Input.spproj", "<Project/>");
        var result = await ConsoleInputTests.RunWithInput("dotnet",
            [Path.Combine(AppContext.BaseDirectory, "sharpest.dll"), "interpret", path], Encoding.UTF8.GetBytes("\uFEFF中😀\r\n\nlast"));
        Assert.Equal(0, result.ExitCode);
        Assert.Equal("\uFEFF中😀\r\n\r\nlast\r\n3\r\n", result.StandardOutput);
        Assert.Empty(result.StandardError);
    }

    [WindowsTheory] [InlineData("release")]
    public async Task Native_run_inherits_stdin_and_keeps_driver_output(string profile)
    {
        using var directory = new TestDirectory();
        ProjectFileTests.Write(directory.Path, "Program.sp", ConsoleInputTests.Source);
        var path = ProjectFileTests.Write(directory.Path, "Input.spproj", "<Project/>");
        var result = await ConsoleInputTests.RunWithInput("dotnet",
            [Path.Combine(AppContext.BaseDirectory, "sharpest.dll"), "run", path, "--profile", profile, "-o", Path.Combine(directory.Path, "input.exe")],
            Encoding.UTF8.GetBytes("\uFEFF中😀\nlast"));
        Assert.Equal(2, result.ExitCode);
        Assert.Contains("已生成", result.StandardOutput);
        Assert.EndsWith("\uFEFF中😀\r\nlast\r\n", result.StandardOutput);
        Assert.Empty(result.StandardError);
    }
}

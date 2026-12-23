using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class CliTests
{
    [Fact]
    public async Task Help_uses_sharpest_extension()
    {
        var result = await RunAsync("--help");
        Assert.Equal(0, result.ExitCode);
        Assert.Contains("<file.sp> [more.sp ...]", result.StandardOutput);
        Assert.DoesNotContain(".cs", result.StandardOutput);
    }

    [Theory]
    [InlineData(".sp")]
    [InlineData(".SP")]
    [InlineData(".sP")]
    public async Task Sharpest_extension_accepts_case_variants_and_spaces(string extension)
    {
        using var directory = new TestDirectory();
        var source = Path.Combine(directory.Path, "Sharpest source" + extension);
        await File.WriteAllTextAsync(source, "static class Program { static int Main() => 42; }");
        var result = await RunAsync("interpret", source);
        Assert.Equal(0, result.ExitCode);
        Assert.Equal("42", result.StandardOutput.Trim());
        Assert.Empty(result.StandardError);
    }

    [Theory]
    [InlineData("check", "2 个文件")]
    [InlineData("interpret", "42")]
    [InlineData("emit-llvm", "target triple")]
    [InlineData("layout", "struct Pair")]
    public async Task Commands_accept_multiple_sharpest_files(string command, string expected)
    {
        using var directory = new TestDirectory();
        var main = Path.Combine(directory.Path, "main.sp");
        var helper = Path.Combine(directory.Path, "helper.sp");
        await File.WriteAllTextAsync(main, "struct Pair { public int Value; } static class Program { static int Main() => Helper.Answer(); }");
        await File.WriteAllTextAsync(helper, "static class Helper { public static int Answer() => 42; }");
        var result = await RunAsync(command, main, helper);
        Assert.Equal(0, result.ExitCode);
        Assert.Contains(expected, result.StandardOutput);
        Assert.Empty(result.StandardError);
    }

    [Theory]
    [InlineData("check")]
    [InlineData("interpret")]
    [InlineData("emit-llvm")]
    [InlineData("layout")]
    [InlineData("build")]
    [InlineData("build-library")]
    [InlineData("run")]
    public async Task Commands_reject_csharp_input_in_a_mixed_file_list(string command)
    {
        using var directory = new TestDirectory();
        var sharpest = Path.Combine(directory.Path, "main.sp");
        var csharp = Path.Combine(directory.Path, "helper.cs");
        await File.WriteAllTextAsync(sharpest, "static class Program { static int Main() => 0; }");
        await File.WriteAllTextAsync(csharp, "static class Helper {}");
        var result = await RunAsync(command, sharpest, csharp);
        Assert.Equal(64, result.ExitCode);
        Assert.Contains("输入必须为 .sp 文件", result.StandardError);
        Assert.Contains(csharp, result.StandardError);
        Assert.Empty(result.StandardOutput);
    }

    [Fact]
    public async Task Missing_source_reports_sharpest_extension()
    {
        var result = await RunAsync("check");
        Assert.Equal(64, result.ExitCode);
        Assert.Contains("至少需要一个 .sp 文件", result.StandardError);
    }

    [Fact]
    public async Task Diagnostics_keep_sharpest_source_path()
    {
        using var directory = new TestDirectory();
        var source = Path.Combine(directory.Path, "invalid.sp");
        await File.WriteAllTextAsync(source, "static class Program { static int Main() => missing; }");
        var result = await RunAsync("check", source);
        Assert.Equal(1, result.ExitCode);
        Assert.Contains(source + "(1,", result.StandardError);
    }

    [WindowsTheory]
    [InlineData("dev")]
    [InlineData("release")]
    public async Task Run_builds_sharpest_source_and_returns_native_exit_code(string profile)
    {
        using var directory = new TestDirectory();
        var source = Path.Combine(directory.Path, "native.sp");
        var executable = Path.Combine(directory.Path, "native.exe");
        await File.WriteAllTextAsync(source, "static class Program { static int Main() => 23; }");
        var result = await RunAsync("run", source, "--profile", profile, "-o", executable);
        Assert.Equal(23, result.ExitCode);
        Assert.True(File.Exists(executable));
        Assert.Empty(result.StandardError);
    }

    private static Task<ProcessResult> RunAsync(params string[] args) =>
        ProcessRunner.RunAsync("dotnet", [Path.Combine(AppContext.BaseDirectory, "sharpest.dll"), .. args]);
}

using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Sharpest.Cli;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ProjectCreationCliTests
{
    [Theory] [InlineData(false)] [InlineData(true)]
    public async Task Create_generates_a_checkable_program_with_default_or_explicit_names(bool named)
    {
        using var directory = new TestDirectory();
        var current = Path.Combine(directory.Path, "当前 工程");
        Directory.CreateDirectory(current);
        var target = named ? Path.Combine(current, "nested output") : current;
        var name = named ? "App & demo" : "当前 工程";
        var result = named
            ? await Run(current, "new", "console", "--name", name, "--output", "nested output")
            : await Run(current, "new", "console");
        Assert.Equal(0, result.ExitCode);
        Assert.Contains("已创建 console 项目", result.StandardOutput);
        Assert.Empty(result.StandardError);
        var project = SharpestProject.Load(Path.Combine(target, name + ".spproj"));
        Assert.Equal(name, project.AssemblyName);
        Assert.False(project.IsLibrary);
        Assert.Equal("dev", project.Profile);
        Assert.Equal(Path.Combine(target, "Program.sp"), Assert.Single(project.SourcePaths));
        Assert.False(Directory.Exists(Path.Combine(target, "bin")));
        Assert.False(Directory.Exists(Path.Combine(target, ".git")));
        Assert.Equal("bin/\r\nobj/\r\nartifacts/\r\n", File.ReadAllText(Path.Combine(target, ".gitignore")));
        foreach (var path in Directory.EnumerateFiles(target))
        {
            var bytes = File.ReadAllBytes(path);
            Assert.False(bytes.Length >= 3 && bytes[0] == 239 && bytes[1] == 187 && bytes[2] == 191);
            Assert.DoesNotContain("\n", Encoding.UTF8.GetString(bytes).Replace("\r\n", ""));
        }
        var check = await Run(target, "check");
        Assert.Equal(0, check.ExitCode);
        Assert.Contains("1 个文件", check.StandardOutput);
        var execution = await Run(target, "interpret");
        Assert.Equal(0, execution.ExitCode);
        Assert.Equal("Hello, Sharpest!\r\n0\r\n", execution.StandardOutput);
        Assert.Empty(execution.StandardError);
    }

    [Fact]
    public void Existing_ignore_and_unrelated_files_are_preserved()
    {
        using var directory = new TestDirectory();
        var ignore = ProjectFileTests.Write(directory.Path, ".gitignore", "custom\n");
        var readme = ProjectFileTests.Write(directory.Path, "README.md", "keep me");
        ProjectCreation.Create(["console", "-n", "App", "-o", directory.Path]);
        Assert.Equal("custom\n", File.ReadAllText(ignore));
        Assert.Equal("keep me", File.ReadAllText(readme));
        Assert.True(File.Exists(Path.Combine(directory.Path, "App.spproj")));
    }

    [Theory]
    [InlineData("Program.sp", false)] [InlineData("App.spproj", false)]
    [InlineData("Program.sp", true)] [InlineData("App.spproj", true)] [InlineData(".gitignore", true)]
    public void Conflicts_are_rejected_before_any_template_file_is_written(string conflict, bool folder)
    {
        using var directory = new TestDirectory();
        var path = Path.Combine(directory.Path, conflict);
        if (folder) Directory.CreateDirectory(path);
        else File.WriteAllText(path, "existing");
        var failure = Assert.Throws<ArgumentException>(() => ProjectCreation.Create(["console", "-n", "App", "-o", directory.Path]));
        Assert.Contains(path, failure.Message);
        Assert.Single(Directory.GetFileSystemEntries(directory.Path));
        if (!folder) Assert.Equal("existing", File.ReadAllText(path));
    }

    public static IEnumerable<object[]> InvalidNewArguments()
    {
        yield return [new[] { "new" }];
        yield return [new[] { "new", "library" }];
        yield return [new[] { "new", "console", "--force" }];
        yield return [new[] { "new", "console", "--" }];
        yield return [new[] { "new", "console", "--output" }];
        yield return [new[] { "new", "console", "--name", "" }];
        yield return [new[] { "new", "console", "-n", "One", "--name", "Two" }];
        yield return [new[] { "new", "console", "-o", "first", "--output", "second" }];
        yield return [new[] { "new", "console", "-n", "../escape", "-o", "untouched" }];
        yield return [new[] { "new", "console", "-n", "NUL", "-o", "untouched" }];
        yield return [new[] { "new", "console", "-n", "$(Name)", "-o", "untouched" }];
        yield return [new[] { "new", "console", "-n", "trailing.", "-o", "untouched" }];
    }

    [Theory] [MemberData(nameof(InvalidNewArguments))]
    public void Invalid_creation_options_do_not_change_the_directory(string[] arguments)
    {
        using var directory = new TestDirectory();
        var options = arguments[1..].Select(argument => argument == "untouched" ? Path.Combine(directory.Path, "untouched") : argument).ToArray();
        if (options is ["console", ..] && !options.Contains("-o") && !options.Contains("--output"))
            options = [.. options, "--output", directory.Path];
        Assert.Throws<ArgumentException>(() => ProjectCreation.Create(options));
        Assert.Empty(Directory.GetFileSystemEntries(directory.Path));
    }

    [Theory] [InlineData(false)] [InlineData(true)]
    public async Task Template_help_does_not_write_files(bool template)
    {
        using var directory = new TestDirectory();
        var result = template ? await Run(directory.Path, "new", "console", "-h") : await Run(directory.Path, "new", "--help");
        Assert.Equal(0, result.ExitCode);
        Assert.Contains("new console", result.StandardOutput);
        Assert.Empty(Directory.GetFileSystemEntries(directory.Path));
    }

    [Fact]
    public async Task New_command_reports_usage_errors_without_creating_files()
    {
        using var directory = new TestDirectory();
        var result = await Run(directory.Path, "new", "library");
        Assert.Equal(64, result.ExitCode);
        Assert.Empty(result.StandardOutput);
        Assert.Contains("console", result.StandardError);
        Assert.Empty(Directory.GetFileSystemEntries(directory.Path));
    }

    [Theory] [InlineData("check", "检查通过")] [InlineData("interpret", "42")]
    [InlineData("emit-llvm", "target triple")] [InlineData("layout", "struct Pair")]
    public async Task Existing_commands_discover_a_project_without_positional_inputs(string command, string expected)
    {
        using var directory = new TestDirectory();
        ProjectFileTests.Write(directory.Path, "App.SPPROJ", "<Project/>");
        ProjectFileTests.Write(directory.Path, "Program.sp", "struct Pair{public int X;}static class Program{static int Main()=>42;}");
        var result = await Run(directory.Path, command);
        Assert.Equal(0, result.ExitCode);
        Assert.Contains(expected, result.StandardOutput);
        Assert.Empty(result.StandardError);
    }

    [Fact]
    public async Task Explicit_input_bypasses_ambiguous_directory_discovery()
    {
        using var directory = new TestDirectory();
        ProjectFileTests.Write(directory.Path, "A.spproj", "<Project/>");
        ProjectFileTests.Write(directory.Path, "B.spproj", "<Project/>");
        ProjectFileTests.Write(directory.Path, "Program.sp", "static class Program{static int Main()=>7;}");
        var ambiguous = await Run(directory.Path, "check");
        Assert.Equal(64, ambiguous.ExitCode);
        Assert.Contains("多个 .spproj", ambiguous.StandardError);
        var explicitInput = await Run(directory.Path, "interpret", "Program.sp");
        Assert.Equal(0, explicitInput.ExitCode);
        Assert.Equal("7", explicitInput.StandardOutput.Trim());
    }

    [Fact]
    public async Task Discovery_keeps_forwarded_options_and_separate_timing_phases()
    {
        using var directory = new TestDirectory();
        var create = await Run(directory.Path, "new", "console", "-n", "App", "--timings", "create.json");
        Assert.Equal(0, create.ExitCode);
        using (var json = JsonDocument.Parse(File.ReadAllText(Path.Combine(directory.Path, "create.json"))))
        {
            var entries = json.RootElement.GetProperty("Entries").Deserialize<BuildTimingEntry[]>()!;
            Assert.Single(entries, entry => entry.Phase == "project.create");
            Assert.DoesNotContain(entries, entry => entry.Phase is "frontend" or "project.load");
        }
        ProjectFileTests.Write(directory.Path, "Program.sp", "static class Program{static int Main(string[] args)=>args.Length;}");
        var result = await Run(directory.Path, "interpret", "--timings", "check.json", "--", "--timings", "--profile", "-o", "input.spproj");
        Assert.Equal(0, result.ExitCode);
        Assert.Equal("4", result.StandardOutput.Trim());
        using var report = JsonDocument.Parse(File.ReadAllText(Path.Combine(directory.Path, "check.json")));
        var phases = report.RootElement.GetProperty("Entries").Deserialize<BuildTimingEntry[]>()!;
        Assert.Single(phases, entry => entry.Phase == "project.discover");
        Assert.Single(phases, entry => entry.Phase == "project.load");
        Assert.Single(phases, entry => entry.Phase == "source.read");
    }

    [Fact]
    public async Task Discovered_library_uses_the_existing_export_validation()
    {
        using var directory = new TestDirectory();
        ProjectFileTests.Write(directory.Path, "Api.spproj", "<Project><PropertyGroup><OutputType>Library</OutputType></PropertyGroup><ItemGroup><NativeExport Include='add' Method='Api.Add'/></ItemGroup></Project>");
        ProjectFileTests.Write(directory.Path, "Api.sp", "public static class Api{public static int Add(int a,int b)=>a+b;}");
        var check = await Run(directory.Path, "check");
        Assert.Equal(0, check.ExitCode);
        var rejected = await Run(directory.Path, "build-library", "--export", "bad=Api.Missing");
        Assert.Equal(64, rejected.ExitCode);
        Assert.Contains("Api.spproj", rejected.StandardError);
        Assert.False(Directory.Exists(Path.Combine(directory.Path, "bin")));
    }

    [WindowsTheory] [InlineData("run", "release")] [InlineData("build", "dev")]
    public async Task Created_project_builds_or_runs_without_an_explicit_project_path(string command, string profile)
    {
        using var directory = new TestDirectory();
        var creation = await Run(directory.Path, "new", "console", "-n", "Demo", "-o", "native project");
        Assert.Equal(0, creation.ExitCode);
        var current = Path.Combine(directory.Path, "native project");
        var result = command == "run" ? await Run(current, command, "--profile", profile)
            : await Run(current, command, "--profile", profile, "-o", "custom output/Demo.exe");
        Assert.Equal(0, result.ExitCode);
        Assert.Contains("已生成", result.StandardOutput);
        Assert.Empty(result.StandardError);
        if (command == "run")
        {
            Assert.EndsWith("Hello, Sharpest!\r\n", result.StandardOutput);
            Assert.True(File.Exists(Path.Combine(current, "bin", profile, "Demo.exe")));
        }
        else
        {
            Assert.False(Directory.Exists(Path.Combine(current, "bin")));
            var executable = Path.Combine(current, "custom output", "Demo.exe");
            var execution = await ProcessRunner.RunAsync(executable, [], TimeSpan.FromSeconds(10));
            Assert.Equal(0, execution.ExitCode);
            Assert.Equal("Hello, Sharpest!\r\n", execution.StandardOutput);
        }
    }

    private static async Task<ProcessResult> Run(string directory, params string[] arguments)
    {
        var start = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = directory, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
        };
        start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "sharpest.dll"));
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        try { await process.WaitForExitAsync(cancellation.Token); }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync();
            throw new TimeoutException("Project CLI test exceeded 15 seconds.");
        }
        return new(process.ExitCode, await output, await error);
    }
}

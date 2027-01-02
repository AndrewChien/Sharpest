using System.Runtime.InteropServices;
using System.Text.Json;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ProjectCliTests
{
    private static string Project(string directory, string properties = "", string items = "", bool library = false)
    {
        ProjectFileTests.Write(directory, "src/Program.sp", library ? "static class Api{public static int Add(int a,int b)=>a+b;public static bool Bad(bool value)=>value;}"
            : "struct Pair{public int Value;}static class Program{static int Main()=>Helper.Answer();}");
        ProjectFileTests.Write(directory, "src/Helper.sp", "static class Helper{public static int Answer()=>42;}");
        return ProjectFileTests.Write(directory, "Example project.SPPROJ", "<Project><PropertyGroup><OutputType>" + (library ? "Library" : "Exe")
            + "</OutputType>" + properties + "</PropertyGroup><ItemGroup>" + items + "</ItemGroup></Project>");
    }
    private static Task<ProcessResult> Run(params string[] args) => ProcessRunner.RunAsync("dotnet",
        [Path.Combine(AppContext.BaseDirectory, "sharpest.dll"), .. args], timeout: TimeSpan.FromSeconds(15));

    [Theory] [InlineData("check", "2 个文件")] [InlineData("interpret", "42")]
    [InlineData("emit-llvm", "target triple")] [InlineData("layout", "struct Pair")]
    public async Task Existing_commands_accept_a_project_with_relative_sources(string command, string expected)
    {
        using var directory = new TestDirectory();
        var result = await Run(command, Project(directory.Path));
        Assert.Equal(0, result.ExitCode);
        Assert.Contains(expected, result.StandardOutput);
        Assert.Empty(result.StandardError);
    }

    [Theory] [InlineData("check", "检查通过")] [InlineData("emit-llvm", "@sharpest_export_add(")]
    public async Task Library_projects_validate_without_a_main_and_emit_c_exports(string command, string expected)
    {
        using var directory = new TestDirectory();
        var project = Project(directory.Path, items: "<NativeExport Include='add' Method='Api.Add'/>", library: true);
        var result = await Run(command, project);
        Assert.Equal(0, result.ExitCode);
        Assert.Contains(expected, result.StandardOutput);
        Assert.Empty(result.StandardError);
    }

    [Theory]
    [InlineData("check", "<NativeExport Include='add' Method='Api.Missing'/>")]
    [InlineData("check", "<NativeExport Include='add' Method='Api.Add'/><NativeExport Include='add' Method='Api.Add'/>")]
    [InlineData("check", "<NativeExport Include='invalid-name' Method='Api.Add'/>")]
    [InlineData("check", "<NativeExport Include='bad' Method='Api.Bad'/>")]
    [InlineData("check", "")]
    public async Task Check_validates_actual_native_export_contracts(string command, string items)
    {
        using var directory = new TestDirectory();
        var project = Project(directory.Path, items: items, library: true);
        var result = await Run(command, project);
        Assert.Equal(64, result.ExitCode);
        Assert.Contains(project, result.StandardError);
        Assert.Empty(result.StandardOutput);
    }

    [Theory] [InlineData(false)] [InlineData(true)]
    public async Task Projects_cannot_be_mixed_with_sources_or_another_project(bool otherProject)
    {
        using var directory = new TestDirectory();
        var project = Project(directory.Path);
        var result = await Run("check", project, otherProject ? project : Path.Combine(directory.Path, "src/Program.sp"));
        Assert.Equal(64, result.ExitCode);
        Assert.Contains("必须单独指定", result.StandardError);
        Assert.Empty(result.StandardOutput);
    }

    [Theory] [InlineData("run", true)] [InlineData("interpret", true)] [InlineData("build-library", false)]
    public async Task Commands_respect_the_declared_output_type(string command, bool library)
    {
        using var directory = new TestDirectory();
        var result = await Run(command, Project(directory.Path, library: library));
        Assert.Equal(64, result.ExitCode);
        Assert.Contains("Library", result.StandardError);
        Assert.Empty(result.StandardOutput);
    }

    [Fact]
    public async Task Project_xml_errors_and_source_errors_keep_separate_exit_codes()
    {
        using var directory = new TestDirectory();
        var project = ProjectFileTests.Write(directory.Path, "Bad.spproj", "<Project");
        var xml = await Run("check", project);
        Assert.Equal(64, xml.ExitCode);
        Assert.Contains(project + "(", xml.StandardError);
        ProjectFileTests.Write(directory.Path, "Bad.spproj", "<Project/>");
        var source = ProjectFileTests.Write(directory.Path, "bad.sp", "static class Program{static int Main()=>missing;}");
        var syntax = await Run("check", project);
        Assert.Equal(1, syntax.ExitCode);
        Assert.Contains(source + "(1,", syntax.StandardError);
    }

    [Fact]
    public async Task Project_loading_is_recorded_separately_from_source_reads()
    {
        using var directory = new TestDirectory();
        var project = Project(directory.Path);
        var report = Path.Combine(directory.Path, "metrics.json");
        var result = await Run("check", project, "--timings", report);
        Assert.Equal(0, result.ExitCode);
        using var json = JsonDocument.Parse(await File.ReadAllTextAsync(report));
        var entries = json.RootElement.GetProperty("Entries").Deserialize<BuildTimingEntry[]>()!;
        Assert.Single(entries, entry => entry.Phase == "project.load");
        Assert.Equal(2, entries.Count(entry => entry.Phase == "source.read"));
    }

    [WindowsTheory] [InlineData("dev")]
    public async Task Native_run_overrides_project_profile_and_uses_project_output_directory(string profile)
    {
        using var directory = new TestDirectory();
        var project = Project(directory.Path, "<AssemblyName>MyApp</AssemblyName><SharpestProfile>release</SharpestProfile>");
        var result = await Run("run", project, "--profile", profile);
        Assert.Equal(42, result.ExitCode);
        Assert.Empty(result.StandardError);
        Assert.True(File.Exists(Path.Combine(directory.Path, "bin", "dev", "MyApp.exe")));
        Assert.False(Directory.Exists(Path.Combine(directory.Path, "bin", "release")));
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Add(int left, int right);

    [WindowsTheory] [InlineData("build")]
    public async Task Native_build_uses_library_exports_and_output_override(string command)
    {
        using var directory = new TestDirectory();
        var project = Project(directory.Path, "<SharpestProfile>release</SharpestProfile>", "<NativeExport Include='add' Method='Api.Add'/>", library: true);
        var output = Path.Combine(directory.Path, "custom output", "api.dll");
        var result = await Run(command, project, "-o", output, "--export", "sum=Api.Add");
        Assert.Equal(0, result.ExitCode);
        Assert.Empty(result.StandardError);
        Assert.True(File.Exists(output));
        var library = NativeLibrary.Load(output);
        try
        {
            Assert.Equal(42, Marshal.GetDelegateForFunctionPointer<Add>(NativeLibrary.GetExport(library, "add"))(17, 25));
            Assert.Equal(42, Marshal.GetDelegateForFunctionPointer<Add>(NativeLibrary.GetExport(library, "sum"))(11, 31));
        }
        finally { NativeLibrary.Free(library); }
        Assert.False(Directory.Exists(Path.Combine(directory.Path, "bin")));
    }
}

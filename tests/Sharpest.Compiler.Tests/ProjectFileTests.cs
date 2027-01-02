using Sharpest.Cli;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ProjectFileTests
{
    internal static string Write(string directory, string relative, string text)
    {
        var path = Path.GetFullPath(Path.Combine(directory, relative));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        return path;
    }

    [Fact]
    public void Default_sources_are_sorted_and_skip_generated_trees()
    {
        using var directory = new TestDirectory();
        var project = Write(directory.Path, "工程 demo.SPPROJ", "<Project/>");
        var last = Write(directory.Path, "nested/z.SP", "static class Helper{public static int Answer()=>42;}");
        var first = Write(directory.Path, "Program.sp", "static class Program{static int Main()=>Helper.Answer();}");
        foreach (var excluded in new[] { "bin", "nested/OBJ", "artifacts", "target", ".git", ".vs", ".idea" })
            Write(directory.Path, excluded + "/bad.sp", "not sharpest");
        Write(directory.Path, "unused.cs", "not sharpest");
        var loaded = SharpestProject.Load(project);
        Assert.Equal(new[] { first, last }.Order(StringComparer.Ordinal), loaded.SourcePaths);
        Assert.Equal("工程 demo", loaded.AssemblyName);
        Assert.False(loaded.IsLibrary);
        Assert.Equal("dev", loaded.Profile);
        Assert.Empty(loaded.Exports);
        Assert.Equal(Path.Combine(directory.Path, "bin", "dev", "工程 demo.exe"), loaded.DefaultOutputPath("dev"));
        var compilation = Compilation.Create(loaded.SourcePaths.Select(path => new SourceFile(path, File.ReadAllText(path))).ToArray());
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(42, compilation.Interpret());
    }

    [Fact]
    public void Explicit_sources_keep_order_and_resolve_shared_paths_from_the_project()
    {
        using var directory = new TestDirectory();
        var shared = Write(directory.Path, "shared/Helper.sp", "static class Helper{}");
        var main = Write(directory.Path, "app/main file.sp", "static class Program{}");
        Write(directory.Path, "app/unused.sp", "not selected");
        var project = Write(directory.Path, "app/App.spproj", """
            <Project><PropertyGroup><EnableDefaultCompileItems>false</EnableDefaultCompileItems>
            <OutputType>Library</OutputType><AssemblyName>NativeApi</AssemblyName><SharpestProfile>release</SharpestProfile>
            <TargetTriple>x86_64-pc-windows-msvc</TargetTriple></PropertyGroup><ItemGroup>
            <Compile Include="../shared/Helper.sp"/><Compile Include="main file.sp"/>
            <NativeExport Include="add" Method="Api.Add"/></ItemGroup></Project>
            """);
        var loaded = SharpestProject.Load(project);
        Assert.Equal(new[] { shared, main }, loaded.SourcePaths);
        Assert.True(loaded.IsLibrary);
        Assert.Equal("release", loaded.Profile);
        Assert.Equal("NativeApi", loaded.AssemblyName);
        Assert.Equal(new NativeExport("add", "Api.Add"), Assert.Single(loaded.Exports));
        Assert.Equal(Path.Combine(directory.Path, "app", "bin", "release", "NativeApi.dll"), loaded.DefaultOutputPath("release"));
    }

    [Fact]
    public void Explicit_external_sources_can_extend_default_sources()
    {
        using var directory = new TestDirectory();
        var main = Write(directory.Path, "app/main.sp", "");
        var shared = Write(directory.Path, "shared.sp", "");
        var project = Write(directory.Path, "app/App.spproj", "<Project><ItemGroup><Compile Include='../shared.sp'/></ItemGroup></Project>");
        Assert.Equal(new[] { main, shared }, SharpestProject.Load(project).SourcePaths);
    }

    [Theory]
    [InlineData("<Other/>")]
    [InlineData("<Project xmlns='urn:msbuild'/>")]
    [InlineData("<Project Sdk='Sharpest.Sdk/0.1.0'/>")]
    [InlineData("<Project><Import Project='Other.spproj'/></Project>")]
    [InlineData("<Project><Target Name='Build'/></Project>")]
    [InlineData("<Project><PropertyGroup><DefineConstants>DEBUG</DefineConstants></PropertyGroup></Project>")]
    [InlineData("<Project><PropertyGroup Condition='true'/></Project>")]
    [InlineData("<Project><ItemGroup><Compile Include='main.sp' Condition='true'/></ItemGroup></Project>")]
    [InlineData("<Project><ItemGroup><Compile Update='main.sp'/></ItemGroup></Project>")]
    [InlineData("<Project><ItemGroup><Compile Include='*.sp'/></ItemGroup></Project>")]
    [InlineData("<Project><ItemGroup><Compile Include='a.sp;b.sp'/></ItemGroup></Project>")]
    [InlineData("<Project><ItemGroup><Compile Include='main.cs'/></ItemGroup></Project>")]
    [InlineData("<Project><ItemGroup><Compile Include='$(Path)/main.sp'/></ItemGroup></Project>")]
    [InlineData("<Project><ItemGroup><Compile/></ItemGroup></Project>")]
    [InlineData("<Project><ItemGroup><NativeExport Include='add'><Method>Api.Add</Method></NativeExport></ItemGroup></Project>")]
    [InlineData("<Project><PropertyGroup><SharpestProfile>fast</SharpestProfile></PropertyGroup></Project>")]
    [InlineData("<Project><PropertyGroup><TargetTriple>x86_64-unknown-linux-gnu</TargetTriple></PropertyGroup></Project>")]
    [InlineData("<Project><PropertyGroup><OutputType>WinExe</OutputType></PropertyGroup></Project>")]
    [InlineData("<Project><PropertyGroup><EnableDefaultCompileItems>1</EnableDefaultCompileItems></PropertyGroup></Project>")]
    [InlineData("<Project><PropertyGroup><AssemblyName>../escape</AssemblyName></PropertyGroup></Project>")]
    [InlineData("<Project><PropertyGroup><OutputType>Exe</OutputType></PropertyGroup><PropertyGroup><OutputType>Library</OutputType></PropertyGroup></Project>")]
    [InlineData("<Project><ItemGroup><NativeExport Include='add' Method='Api.Add'/></ItemGroup></Project>")]
    [InlineData("<Project>unexpected text</Project>")]
    [InlineData("<Project><PropertyGroup>unexpected text</PropertyGroup></Project>")]
    [InlineData("<Project><PropertyGroup><AssemblyName> </AssemblyName></PropertyGroup></Project>")]
    [InlineData("<Project><ItemGroup><ProjectReference Include='Other.spproj'/></ItemGroup></Project>")]
    [InlineData("<Project><ItemGroup><Compile Include='./main.sp'/></ItemGroup></Project>")]
    [InlineData("<Project><PropertyGroup><EnableDefaultCompileItems>false</EnableDefaultCompileItems></PropertyGroup><ItemGroup><Compile Include='main.sp'/><Compile Include='./main.sp'/></ItemGroup></Project>")]
    public void Unsupported_or_ambiguous_configuration_is_rejected_with_its_path(string xml)
    {
        using var directory = new TestDirectory();
        Write(directory.Path, "main.sp", "static class Program{static int Main()=>0;}");
        var project = Write(directory.Path, "Invalid.spproj", xml);
        var failure = Assert.Throws<ArgumentException>(() => SharpestProject.Load(project));
        Assert.Contains(project + "(", failure.Message);
    }

    [Theory]
    [InlineData("<Project")]
    [InlineData("<!DOCTYPE Project [<!ENTITY file SYSTEM 'file:///unavailable'>]><Project>&file;</Project>")]
    public void Invalid_xml_and_external_entities_are_rejected(string xml)
    {
        using var directory = new TestDirectory();
        var project = Write(directory.Path, "Invalid.spproj", xml);
        var failure = Assert.Throws<ArgumentException>(() => SharpestProject.Load(project));
        Assert.Contains(project + "(", failure.Message);
        Assert.Contains("XML", failure.Message);
    }

    [Fact]
    public void Missing_explicit_sources_keep_the_file_error()
    {
        using var directory = new TestDirectory();
        var project = Write(directory.Path, "Missing.spproj", "<Project><ItemGroup><Compile Include='missing.sp'/></ItemGroup></Project>");
        var failure = Assert.Throws<FileNotFoundException>(() => SharpestProject.Load(project));
        Assert.Equal(Path.Combine(directory.Path, "missing.sp"), failure.FileName);
    }

    [Fact]
    public void Empty_projects_are_rejected()
    {
        using var directory = new TestDirectory();
        var project = Write(directory.Path, "Empty.spproj", "<Project/>");
        Assert.Contains("项目没有 .sp 源码", Assert.Throws<ArgumentException>(() => SharpestProject.Load(project)).Message);
    }
}

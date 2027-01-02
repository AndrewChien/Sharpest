using Sharpest.Cli;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ProjectDiscoveryTests
{
    [Theory] [InlineData("App.spproj")] [InlineData("工程 demo.SPPROJ")] [InlineData(".app.SpPrOj")]
    public void Discovery_selects_the_only_project_in_the_current_directory(string name)
    {
        using var directory = new TestDirectory();
        var path = ProjectFileTests.Write(directory.Path, name, "<Project/>");
        ProjectFileTests.Write(directory.Path, "unrelated.csproj", "<Project/>");
        ProjectFileTests.Write(directory.Path, "nested/Other.spproj", "<Project/>");
        Directory.CreateDirectory(Path.Combine(directory.Path, "directory.spproj"));
        Assert.Equal(path, SharpestProject.FindInDirectory(directory.Path));
    }

    [Fact]
    public void Discovery_does_not_search_parent_or_child_directories_or_infer_loose_sources()
    {
        using var directory = new TestDirectory();
        ProjectFileTests.Write(directory.Path, "Parent.spproj", "<Project/>");
        var current = Path.Combine(directory.Path, "child");
        ProjectFileTests.Write(current, "Program.sp", "static class Program{static int Main()=>0;}");
        ProjectFileTests.Write(current, "nested/Nested.spproj", "<Project/>");
        var failure = Assert.Throws<ArgumentException>(() => SharpestProject.FindInDirectory(current));
        Assert.Contains("当前目录没有项目", failure.Message);
        Assert.Contains(current, failure.Message);
    }

    [Fact]
    public void Ambiguous_discovery_lists_all_candidates_in_stable_order()
    {
        using var directory = new TestDirectory();
        var later = ProjectFileTests.Write(directory.Path, "Z.spproj", "<Project/>");
        var earlier = ProjectFileTests.Write(directory.Path, "A.SPPROJ", "<Project/>");
        var failure = Assert.Throws<ArgumentException>(() => SharpestProject.FindInDirectory(directory.Path));
        Assert.Contains("请显式指定", failure.Message);
        Assert.True(failure.Message.IndexOf(earlier, StringComparison.Ordinal) < failure.Message.IndexOf(later, StringComparison.Ordinal));
    }
}

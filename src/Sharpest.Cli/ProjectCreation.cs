using System.Text;
using System.Xml.Linq;

namespace Sharpest.Cli;

internal static class ProjectCreation
{
    public static string Create(string[] arguments)
    {
        if (arguments.Length == 0 || arguments[0] != "console")
            throw new ArgumentException("new 需要 console 模板：sharpest new console [-n name] [-o directory]。");
        string? name = null;
        string? output = null;
        for (var index = 1; index < arguments.Length; index++)
        {
            var option = arguments[index];
            if (option is not ("-n" or "--name" or "-o" or "--output"))
                throw new ArgumentException($"new 不支持选项 {option}。");
            if (++index == arguments.Length || string.IsNullOrWhiteSpace(arguments[index]) || arguments[index].StartsWith('-'))
                throw new ArgumentException($"{option} 需要一个值。");
            if (option is "-n" or "--name")
            {
                if (name is not null) throw new ArgumentException("项目名称只能指定一次。");
                name = arguments[index];
            }
            else
            {
                if (output is not null) throw new ArgumentException("输出目录只能指定一次。");
                output = arguments[index];
            }
        }
        var directory = Path.GetFullPath(output ?? ".");
        name ??= Path.GetFileName(Path.TrimEndingDirectorySeparator(directory));
        var stem = name.Split('.')[0].ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(name) || name != name.Trim() || name is "." or ".." ||
            name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name.IndexOfAny(['/', '\\', '<', '>', ':', '"', '|', '?', '*']) >= 0 ||
            name.Any(character => character < 32) || name.EndsWith('.') ||
            name.Contains("$(", StringComparison.Ordinal) || name.Contains("@(", StringComparison.Ordinal) || name.Contains("%(", StringComparison.Ordinal) ||
            stem is "CON" or "PRN" or "AUX" or "NUL" ||
            stem.Length == 4 && (stem.StartsWith("COM", StringComparison.Ordinal) || stem.StartsWith("LPT", StringComparison.Ordinal)) && stem[3] is >= '1' and <= '9')
            throw new ArgumentException("项目名称必须是有效的单个文件名，不能使用表达式或保留设备名；请用 -n 指定名称。");
        var project = Path.Combine(directory, name + ".spproj");
        var program = Path.Combine(directory, "Program.sp");
        var existing = Directory.Exists(directory) ? Directory.GetFileSystemEntries(directory) : [];
        bool Exists(string path) => existing.Any(entry => Path.GetFileName(entry).Equals(Path.GetFileName(path), StringComparison.OrdinalIgnoreCase));
        foreach (var path in new[] { project, program })
            if (Exists(path)) throw new ArgumentException($"新建项目不会覆盖已有路径：{path}");
        var ignore = Path.Combine(directory, ".gitignore");
        if (Exists(ignore) && !File.Exists(ignore))
            throw new ArgumentException($"无法保留已有 .gitignore 路径：{ignore}");
        using var resource = typeof(ProjectCreation).Assembly.GetManifestResourceStream("Sharpest.Cli.ConsoleTemplate.sp")!;
        using var reader = new StreamReader(resource);
        var source = reader.ReadToEnd();
        var xml = new XElement("Project", new XElement("PropertyGroup",
            new XElement("OutputType", "Exe"), new XElement("AssemblyName", name))).ToString() + "\n";
        Directory.CreateDirectory(directory);
        var created = new List<string>();
        try
        {
            Write(program, source);
            Write(project, xml);
            if (!Exists(ignore)) Write(ignore, "bin/\nobj/\nartifacts/\n");
        }
        catch
        {
            // Only paths successfully opened with CreateNew belong to this operation.
            foreach (var path in created.AsEnumerable().Reverse()) File.Delete(path);
            throw;
        }
        return project;

        void Write(string path, string content)
        {
            using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            created.Add(path);
            using var writer = new StreamWriter(stream, new UTF8Encoding(false));
            writer.Write(content.Replace("\r\n", "\n").Replace("\n", "\r\n"));
        }
    }
}

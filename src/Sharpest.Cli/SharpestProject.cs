using System.Xml;
using System.Xml.Linq;
using Sharpest.Compiler;

namespace Sharpest.Cli;

public sealed record SharpestProject(string ProjectPath, IReadOnlyList<string> SourcePaths,
    string AssemblyName, bool IsLibrary, string Profile, IReadOnlyList<NativeExport> Exports)
{
    public string DefaultOutputPath(string profile) => Path.Combine(Path.GetDirectoryName(ProjectPath)!,
        "bin", profile, AssemblyName + (IsLibrary ? ".dll" : ".exe"));

    public static string FindInDirectory(string directory)
    {
        directory = Path.GetFullPath(directory);
        var projects = Directory.EnumerateFiles(directory)
            .Where(path => Path.GetExtension(path).Equals(".spproj", StringComparison.OrdinalIgnoreCase))
            .Order(StringComparer.Ordinal).ToArray();
        return projects.Length switch
        {
            1 => projects[0],
            0 => throw new ArgumentException($"至少需要一个 .sp 文件或单个 .spproj 项目；当前目录没有项目：{directory}"),
            _ => throw new ArgumentException($"当前目录有多个 .spproj 项目，请显式指定：{string.Join(", ", projects)}")
        };
    }

    public static SharpestProject Load(string path)
    {
        path = Path.GetFullPath(path);
        var directory = Path.GetDirectoryName(path)!;
        XDocument document;
        try
        {
            using var reader = XmlReader.Create(path, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            document = XDocument.Load(reader, LoadOptions.SetLineInfo);
        }
        catch (XmlException error)
        {
            throw new ArgumentException($"{path}({error.LineNumber},{error.LinePosition}): 项目 XML 无效：{error.Message}", error);
        }
        var root = document.Root!;
        if (root.Name != "Project") throw Error("根元素必须是无命名空间的 Project。", root);
        Attributes(root);
        Container(root);
        var properties = new Dictionary<string, string>(StringComparer.Ordinal);
        var includes = new List<(string Value, XElement Element)>();
        var exports = new List<NativeExport>();
        foreach (var group in root.Elements())
        {
            Attributes(group);
            Container(group);
            if (group.Name == "PropertyGroup")
                foreach (var property in group.Elements())
                {
                    Attributes(property);
                    if (property.HasElements || property.Name.Namespace != XNamespace.None || property.Name.LocalName is not
                        ("OutputType" or "AssemblyName" or "SharpestProfile" or "TargetTriple" or "EnableDefaultCompileItems"))
                        throw Error($"不支持的项目属性：{property.Name}。", property);
                    var value = Literal(property.Value, property);
                    if (!properties.TryAdd(property.Name.LocalName, value))
                        throw Error($"项目属性重复：{property.Name}。", property);
                }
            else if (group.Name == "ItemGroup")
                foreach (var item in group.Elements())
                {
                    if (item.Name == "Compile")
                    {
                        Attributes(item, "Include");
                        Empty(item);
                        includes.Add((Required(item, "Include"), item));
                    }
                    else if (item.Name == "NativeExport")
                    {
                        Attributes(item, "Include", "Method");
                        Empty(item);
                        exports.Add(new(Required(item, "Include"), Required(item, "Method")));
                    }
                    else throw Error($"不支持的项目项：{item.Name}。", item);
                }
            else throw Error($"不支持的项目元素：{group.Name}。", group);
        }
        var outputType = properties.GetValueOrDefault("OutputType", "Exe");
        if (outputType is not ("Exe" or "Library")) throw Error("OutputType 只支持 Exe 或 Library。", root);
        var profile = properties.GetValueOrDefault("SharpestProfile", "dev");
        if (profile is not ("dev" or "release")) throw Error("SharpestProfile 只支持 dev 或 release。", root);
        if (properties.GetValueOrDefault("TargetTriple", "x86_64-pc-windows-msvc") != "x86_64-pc-windows-msvc")
            throw Error("当前只支持 TargetTriple=x86_64-pc-windows-msvc。", root);
        var defaults = properties.GetValueOrDefault("EnableDefaultCompileItems", "true");
        if (!bool.TryParse(defaults, out var discover)) throw Error("EnableDefaultCompileItems 必须是 true 或 false。", root);
        var name = properties.GetValueOrDefault("AssemblyName", Path.GetFileNameWithoutExtension(path));
        if (name.Length == 0 || name is "." or ".." || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            name.EndsWith('.') || name.EndsWith(' ')) throw Error("AssemblyName 必须是有效的单个文件名。", root);
        if (outputType == "Exe" && exports.Count != 0) throw Error("NativeExport 只用于 OutputType=Library。", root);
        var sources = discover ? Discover(directory).Order(StringComparer.Ordinal).ToList() : [];
        var unique = new HashSet<string>(sources, OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        foreach (var (value, element) in includes)
        {
            if (value.IndexOfAny(['*', '?', ';']) >= 0) throw Error("Compile Include 只接受单个字面文件路径；尚不支持通配符或分号列表。", element);
            var source = Path.GetFullPath(value, directory);
            if (!Path.GetExtension(source).Equals(".sp", StringComparison.OrdinalIgnoreCase))
                throw Error($"Compile Include 必须是 .sp 文件：{value}。", element);
            if (!unique.Add(source)) throw Error($"源码重复：{value}；显式列举全部源码时请设置 EnableDefaultCompileItems=false。", element);
            if (!File.Exists(source)) throw new FileNotFoundException($"{path}: 项目源码不存在：{source}", source);
            sources.Add(source);
        }
        if (sources.Count == 0) throw Error("项目没有 .sp 源码。", root);
        return new(path, sources, name, outputType == "Library", profile, exports);

        ArgumentException Error(string message, XObject node)
        {
            var line = (IXmlLineInfo)node;
            return new($"{path}({line.LineNumber},{line.LinePosition}): {message}");
        }
        void Attributes(XElement element, params string[] allowed)
        {
            foreach (var attribute in element.Attributes())
                if (attribute.Name.Namespace != XNamespace.None || !allowed.Contains(attribute.Name.LocalName))
                    throw Error($"不支持的项目属性或元数据：{attribute.Name}。", attribute);
        }
        void Container(XElement element)
        {
            if (element.Nodes().OfType<XText>().Any(text => !string.IsNullOrWhiteSpace(text.Value)))
                throw Error("容器元素不能包含文本。", element);
        }
        void Empty(XElement element)
        {
            Container(element);
            if (element.HasElements) throw Error("项目项仅接受属性，不接受子元素。", element);
        }
        string Required(XElement element, string attribute) => element.Attribute(attribute) is { } value
            ? Literal(value.Value, value) : throw Error($"缺少 {attribute}。", element);
        string Literal(string value, XObject node)
        {
            value = value.Trim();
            if (value.Length == 0 || value.Contains("$(", StringComparison.Ordinal) || value.Contains("@(", StringComparison.Ordinal) ||
                value.Contains("%(", StringComparison.Ordinal)) throw Error("项目值须为非空字面量，不支持 MSBuild 表达式。", node);
            return value;
        }
    }

    private static IEnumerable<string> Discover(string directory)
    {
        string[] ignored = ["bin", "obj", "artifacts", "target", ".git", ".vs", ".idea"];
        var pending = new Stack<string>();
        pending.Push(directory);
        while (pending.TryPop(out var current))
            foreach (var entry in Directory.EnumerateFileSystemEntries(current))
            {
                var attributes = File.GetAttributes(entry);
                if ((attributes & FileAttributes.ReparsePoint) != 0) continue;
                if ((attributes & FileAttributes.Directory) != 0)
                {
                    if (!ignored.Contains(Path.GetFileName(entry), StringComparer.OrdinalIgnoreCase))
                        pending.Push(entry);
                }
                else if (Path.GetExtension(entry).Equals(".sp", StringComparison.OrdinalIgnoreCase)) yield return entry;
            }
    }
}

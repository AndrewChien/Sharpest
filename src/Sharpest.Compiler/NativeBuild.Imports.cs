namespace Sharpest.Compiler;

public static partial class NativeBuild
{
    private static async Task<IReadOnlyList<string>> BuildImportLibraries(Compilation compilation, string outputPath, NativeToolchain toolchain)
    {
        var imports = NativeImport.Functions(compilation.Lir!);
        if (imports.Count == 0) return [];
        using var timing = compilation.Timings?.Measure("native.imports");
        var librarian = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(toolchain.LinkerPath))!, "lib.exe");
        if (!File.Exists(librarian)) throw new InvalidOperationException($"原生导入需要与链接器同目录的 MSVC lib.exe：{librarian}");
        var libraries = new List<string>();
        foreach (var group in imports.GroupBy(function => function.NativeImport!.Library, StringComparer.OrdinalIgnoreCase))
        {
            var definition = Path.ChangeExtension(outputPath, $".import{libraries.Count}.def");
            var library = Path.ChangeExtension(definition, ".lib");
            var entries = group.Select(function => function.NativeImport!.EntryPoint).Distinct().Order(StringComparer.Ordinal);
            await File.WriteAllTextAsync(definition, $"LIBRARY {group.Key}\nEXPORTS\n" + string.Join("\n", entries.Select(entry => "  " + entry)) + "\n");
            var result = await ProcessRunner.RunAsync(librarian, ["/nologo", "/machine:x64", $"/def:{definition}", $"/out:{library}"], TimeSpan.FromSeconds(20));
            if (result.ExitCode != 0) throw new InvalidOperationException($"生成 {group.Key} 导入库失败（{result.ExitCode}）：\n{result.StandardOutput}{result.StandardError}");
            libraries.Add(library);
        }
        return libraries;
    }
}

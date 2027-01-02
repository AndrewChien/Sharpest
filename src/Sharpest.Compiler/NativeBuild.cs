using System.Diagnostics;

namespace Sharpest.Compiler;

public sealed record NativeToolchain(string LinkerPath, string Kernel32Path, string? RuntimeLibraryPath = null)
{
    public static NativeToolchain Discover()
    {
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("当前原生链接只支持 Windows x64。");
        var linker = Environment.GetEnvironmentVariable("SHARPEST_LINKER");
        if (string.IsNullOrWhiteSpace(linker))
        {
            var vswhere = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                "Microsoft Visual Studio", "Installer", "vswhere.exe");
            if (!File.Exists(vswhere))
                throw new InvalidOperationException("找不到 vswhere；请安装 MSVC x64 工具，或设置 SHARPEST_LINKER。");
            var discovery = ProcessRunner.RunAsync(vswhere,
                ["-latest", "-products", "*", "-requires", "Microsoft.VisualStudio.Component.VC.Tools.x86.x64",
                    "-property", "installationPath"]).GetAwaiter().GetResult();
            if (discovery.ExitCode != 0) throw new InvalidOperationException(discovery.StandardError);
            var installation = discovery.StandardOutput.Trim();
            var root = Path.Combine(installation, "VC", "Tools", "MSVC");
            linker = VersionedDirectories(root).Select(dir => Path.Combine(dir, "bin", "Hostx64", "x64", "link.exe"))
                .FirstOrDefault(File.Exists);
        }
        var kernel32 = Environment.GetEnvironmentVariable("SHARPEST_KERNEL32_LIB");
        if (string.IsNullOrWhiteSpace(kernel32))
        {
            var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                "Windows Kits", "10", "Lib");
            kernel32 = VersionedDirectories(root).Select(dir => Path.Combine(dir, "um", "x64", "kernel32.lib"))
                .FirstOrDefault(File.Exists);
        }
        if (string.IsNullOrWhiteSpace(linker) || !File.Exists(linker))
            throw new InvalidOperationException("找不到 MSVC x64 link.exe；请安装 C++ 构建工具或设置 SHARPEST_LINKER。");
        if (string.IsNullOrWhiteSpace(kernel32) || !File.Exists(kernel32))
            throw new InvalidOperationException("找不到 Windows SDK x64 kernel32.lib；请安装 SDK 或设置 SHARPEST_KERNEL32_LIB。");
        var toolchain = new NativeToolchain(Path.GetFullPath(linker), Path.GetFullPath(kernel32));
        return toolchain with { RuntimeLibraryPath = toolchain.ResolveRuntimeLibrary() };
    }

    internal string ResolveRuntimeLibrary()
    {
        var path = RuntimeLibraryPath ?? Environment.GetEnvironmentVariable("SHARPEST_NATIVE_RUNTIME_LIB");
        if (string.IsNullOrWhiteSpace(path))
            path = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(LinkerPath))!,
                "..", "..", "..", "lib", "x64", "libcmt.lib");
        path = Path.GetFullPath(path);
        if (!File.Exists(path))
            throw new InvalidOperationException($"找不到 MSVC x64 libcmt.lib：{path}；请安装 C++ x64 运行库，或设置 SHARPEST_NATIVE_RUNTIME_LIB。");
        return path;
    }

    internal string ResolveMemoryLibrary()
    {
        var path = Path.Combine(Path.GetDirectoryName(ResolveRuntimeLibrary())!, "libvcruntime.lib");
        if (!File.Exists(path))
            throw new InvalidOperationException($"找不到同版本 MSVC x64 libvcruntime.lib：{path}；请安装 C++ x64 运行库，或通过 SHARPEST_NATIVE_RUNTIME_LIB 指定包含 libcmt.lib 和 libvcruntime.lib 的目录中的 libcmt.lib。");
        return path;
    }

    private static IEnumerable<string> VersionedDirectories(string root) => !Directory.Exists(root) ? [] :
        Directory.EnumerateDirectories(root).Select(path => (Path: path, Version: ParseVersion(path)))
            .Where(item => item.Version is not null).OrderByDescending(item => item.Version).Select(item => item.Path);

    private static Version? ParseVersion(string path) => Version.TryParse(Path.GetFileName(path), out var version) ? version : null;
}

public sealed record NativeBuildResult(string ExecutablePath, string ObjectPath, string LlvmPath);
public sealed record NativeLibraryBuildResult(string LibraryPath, string ObjectPath, string LlvmPath);
public sealed record ProcessResult(int ExitCode, string StandardOutput, string StandardError);

public static partial class NativeBuild
{
    public static async Task<NativeBuildResult> BuildAsync(Compilation compilation, string outputPath,
        bool optimize = false, NativeToolchain? toolchain = null, NativeObjectCache? cache = null)
    {
        cache?.Reset();
        compilation.Timings?.TrackObjectCache(cache);
        if (!compilation.Success) throw new InvalidOperationException("存在编译错误，不能生成原生程序。");
        outputPath = Path.GetFullPath(outputPath);
        if (!Path.GetExtension(outputPath).Equals(".exe", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("当前输出必须使用 .exe 扩展名。", nameof(outputPath));
        var ir = compilation.EmitLlvm();
        string runtimeLibrary, memoryLibrary;
        using (compilation.Timings?.Measure("native.toolchain"))
        {
            toolchain ??= NativeToolchain.Discover();
            runtimeLibrary = toolchain.ResolveRuntimeLibrary();
            memoryLibrary = toolchain.ResolveMemoryLibrary();
        }
        Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);
        var llvmPath = Path.ChangeExtension(outputPath, ".ll");
        var objectPath = Path.ChangeExtension(outputPath, ".obj");
        using (compilation.Timings?.Measure("native.write-ir")) await File.WriteAllTextAsync(llvmPath, ir);
        using (compilation.Timings?.Measure("native.object"))
            NativeLlvm.EmitObject(ir, objectPath, optimize, compilation.Lir!.LayoutTypes,
                Path.ChangeExtension(outputPath, ".codegen.ll"), compilation.Timings, cache);
        compilation.Timings?.RecordGenericObject(objectPath);
        string? startup;
        using (compilation.Timings?.Measure("native.startup"))
            startup = NativeCpuStartup.Emit(objectPath, library: false, optimize);
        var arguments = new List<string>
        {
            "/nologo", "/machine:x64", "/subsystem:console", startup is null ? "/entry:sharpest_entry" : "/entry:sharpest_runtime_entry", "/nodefaultlib",
            "/opt:ref", "/opt:icf", "/Brepro", $"/out:{outputPath}", objectPath, toolchain.Kernel32Path, runtimeLibrary, memoryLibrary
        };
        arguments.AddRange(await BuildImportLibraries(compilation, outputPath, toolchain));
        if (compilation.Lir!.EntryPoint!.Parameters.Count == 1)
        {
            var shell32 = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(toolchain.Kernel32Path))!, "shell32.lib");
            if (!File.Exists(shell32))
                throw new InvalidOperationException($"带参数的 Main 需要与 kernel32.lib 同目录的 Windows SDK x64 shell32.lib：{shell32}");
            arguments.Add(shell32);
        }
        if (startup is not null) arguments.Add(startup);
        ProcessResult result;
        using (compilation.Timings?.Measure("native.link"))
            result = await ProcessRunner.RunAsync(toolchain.LinkerPath, arguments);
        if (result.ExitCode != 0)
            throw new InvalidOperationException($"原生链接失败（{result.ExitCode}）：\n{result.StandardOutput}{result.StandardError}");
        return new(outputPath, objectPath, llvmPath);
    }

    public static async Task<NativeLibraryBuildResult> BuildLibraryAsync(Compilation compilation, string outputPath,
        IReadOnlyList<NativeExport> exports, bool optimize = false, NativeToolchain? toolchain = null, NativeObjectCache? cache = null)
    {
        cache?.Reset();
        compilation.Timings?.TrackObjectCache(cache);
        if (!compilation.Success) throw new InvalidOperationException("存在编译错误，不能生成原生库。");
        outputPath = Path.GetFullPath(outputPath);
        if (!Path.GetExtension(outputPath).Equals(".dll", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("原生库输出必须使用 .dll 扩展名。", nameof(outputPath));
        var ir = compilation.EmitLibraryLlvm(exports);
        string runtimeLibrary, memoryLibrary;
        using (compilation.Timings?.Measure("native.toolchain"))
        {
            toolchain ??= NativeToolchain.Discover();
            runtimeLibrary = toolchain.ResolveRuntimeLibrary();
            memoryLibrary = toolchain.ResolveMemoryLibrary();
        }
        Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);
        var llvmPath = Path.ChangeExtension(outputPath, ".ll");
        var objectPath = Path.ChangeExtension(outputPath, ".obj");
        using (compilation.Timings?.Measure("native.write-ir")) await File.WriteAllTextAsync(llvmPath, ir);
        using (compilation.Timings?.Measure("native.object"))
            NativeLlvm.EmitObject(ir, objectPath, optimize, compilation.Lir!.LayoutTypes,
                Path.ChangeExtension(outputPath, ".codegen.ll"), compilation.Timings, cache);
        compilation.Timings?.RecordGenericObject(objectPath);
        string? startup;
        using (compilation.Timings?.Measure("native.startup"))
            startup = NativeCpuStartup.Emit(objectPath, library: true, optimize);
        var importLibrary = Path.ChangeExtension(outputPath, ".lib");
        var arguments = new List<string>
        {
            "/nologo", "/machine:x64", "/dll", startup is null ? "/noentry" : "/entry:sharpest_dll_entry", "/nodefaultlib", "/opt:ref", "/opt:icf", "/Brepro",
            $"/out:{outputPath}", $"/implib:{importLibrary}", objectPath, toolchain.Kernel32Path, runtimeLibrary, memoryLibrary
        };
        if (startup is not null) arguments.Add(startup);
        arguments.AddRange(await BuildImportLibraries(compilation, outputPath, toolchain));
        arguments.AddRange(exports.Select(e => $"/export:{e.Name}=sharpest_export_{e.Name}"));
        ProcessResult result;
        using (compilation.Timings?.Measure("native.link"))
            result = await ProcessRunner.RunAsync(toolchain.LinkerPath, arguments);
        if (result.ExitCode != 0)
            throw new InvalidOperationException($"原生库链接失败（{result.ExitCode}）：\n{result.StandardOutput}{result.StandardError}");
        return new(outputPath, objectPath, llvmPath);
    }
}

public static class ProcessRunner
{
    public static async Task<ProcessResult> RunAsync(string executable, IEnumerable<string> arguments,
        TimeSpan? timeout = null, System.Text.Encoding? outputEncoding = null)
    {
        var start = new ProcessStartInfo(executable)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = outputEncoding ?? System.Text.Encoding.UTF8,
            StandardErrorEncoding = outputEncoding ?? System.Text.Encoding.UTF8,
            CreateNoWindow = true
        };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        using var process = Process.Start(start) ?? throw new InvalidOperationException($"无法启动 {executable}。");
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        using var cancellation = new CancellationTokenSource(timeout ?? TimeSpan.FromSeconds(60));
        try { await process.WaitForExitAsync(cancellation.Token); }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync();
            throw new TimeoutException($"进程 {executable} 超时。");
        }
        return new(process.ExitCode, await stdout, await stderr);
    }
}

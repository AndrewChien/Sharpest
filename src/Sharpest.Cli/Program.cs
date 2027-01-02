using System.Diagnostics;
using System.Text.Json;
using Sharpest.Compiler;
using Sharpest.Cli;

Console.OutputEncoding = new System.Text.UTF8Encoding(false);

return await MainAsync(args);

static Task<int> MainAsync(string[] args)
{
    var separator = Array.IndexOf(args, "--");
    var index = Array.IndexOf(args, "--timings", 0, separator < 0 ? args.Length : separator);
    return index < 0 ? RunCommandAsync(args, null) : RunWithTimingsAsync(args, index);
}

static async Task<int> RunWithTimingsAsync(string[] args, int index)
{
    try
    {
        var separator = Array.IndexOf(args, "--");
        var optionCount = separator < 0 ? args.Length : separator;
        if (index + 1 == optionCount || args[index + 1].StartsWith('-') ||
            args.Take(optionCount).Count(a => a == "--timings") != 1)
            throw new ArgumentException("--timings 需要一个输出路径，且只能指定一次。");
        var path = Path.GetFullPath(args[index + 1]);
        var commandArgs = args[..index].Concat(args[(index + 2)..]).ToArray();
        var timings = new BuildTimings();
        int exitCode;
        using (timings.Measure("command")) exitCode = await RunCommandAsync(commandArgs, timings);
        var report = new
        {
            SchemaVersion = 2,
            Command = commandArgs.FirstOrDefault(),
            ExitCode = exitCode,
            timings.TimestampFrequency,
            ProcessStartupIncluded = false,
            AllocationScope = "Process-wide managed allocations; nested entries overlap; native allocations excluded.",
            timings.Cache,
            timings.GenericDefinitions,
            timings.GenericInstantiations,
            GenericCodeSizeScope = "Object symbol extent including trailing alignment; excludes inlined copies, optimizer clones and linked dependencies. Zero means the original symbol is absent. Null means not measured.",
            timings.Entries
        };
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllTextAsync(path, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }) + "\n");
        return exitCode;
    }
    catch (ArgumentException exception) { Console.Error.WriteLine(exception.Message); return 64; }
    catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
    {
        Console.Error.WriteLine($"SHP9001: {exception.Message}");
        return 2;
    }
}

static async Task<int> RunCommandAsync(string[] args, BuildTimings? timings)
{
    if (args.Length == 0 || args is ["--help"] or ["-h"])
    {
        Console.WriteLine("""
            Sharpest 原生编译器原型
              sharpest new console [-n name] [-o directory]
              sharpest check <file.sp> [more.sp ...]
              sharpest interpret <file.sp> [more.sp ...] [-- args ...]
              sharpest emit-llvm <file.sp> [more.sp ...]
              sharpest layout <file.sp> [more.sp ...]
              sharpest build <file.sp> [more.sp ...] [-o path.exe] [--profile dev|release]
              sharpest build-library <file.sp> [more.sp ...] --export name=Full.Type.Method [-o path.dll] [--profile dev|release]
              sharpest run <file.sp> [more.sp ...] [-o path.exe] [--profile dev|release] [-- args ...]

            以上命令可用单个 <project.spproj> 替代源码列表；build 按项目 OutputType 生成 EXE 或 DLL。
            省略输入时在当前目录查找唯一 .spproj；不搜索父目录或子目录。
            项目默认输出到项目目录 bin/<profile>/；-o 和 --profile 可覆盖默认配置。
            任意命令可附加 --timings path.json，记录分阶段诊断（不含进程启动）。
            build/build-library/run 可附加 --cache-dir path，复用已验证的原生对象；默认禁用。

            目前支持 int/byte/bool、Copy struct、唯一 class、数组/视图/集合、静态函数和基本控制流。
            原生目标：Windows x64。LLVM 20.1.2 随 NuGet 依赖还原；链接需要 MSVC 和 Windows SDK。
            """);
        return args.Length == 0 ? 64 : 0;
    }
    try
    {
        var command = args[0];
        if (command == "new")
        {
            if (args is ["new", "--help" or "-h"] or ["new", "console", "--help" or "-h"])
            {
                Console.WriteLine("sharpest new console [-n|--name name] [-o|--output directory]");
                Console.WriteLine("默认使用当前目录及目录名；保留已有文件，不执行构建、依赖恢复或 Git 初始化。");
                return 0;
            }
            string created;
            using (timings?.Measure("project.create")) created = ProjectCreation.Create(args[1..]);
            Console.WriteLine($"已创建 console 项目：{created}");
            Console.WriteLine($"运行：sharpest run \"{created}\"");
            return 0;
        }
        if (command is not ("check" or "interpret" or "emit-llvm" or "layout" or "build" or "build-library" or "run"))
            throw new ArgumentException($"未知命令 {command}。使用 --help 查看帮助。");
        var separator = Array.IndexOf(args, "--");
        var programArguments = separator < 0 ? [] : args[(separator + 1)..];
        if (separator >= 0)
        {
            if (command is not ("run" or "interpret"))
                throw new ArgumentException("-- 参数透传只用于 run 或 interpret。");
            args = args[..separator];
        }
        var inputs = new List<string>();
        var exports = new List<NativeExport>();
        string? output = null;
        string? profile = null;
        NativeObjectCache? cache = null;
        for (var i = 1; i < args.Length; i++)
        {
            if (args[i] is "-o" or "--out")
            {
                if (++i == args.Length) throw new ArgumentException("-o 需要输出路径。");
                output = args[i];
            }
            else if (args[i] == "--profile")
            {
                if (++i == args.Length || args[i] is not ("dev" or "release"))
                    throw new ArgumentException("--profile 必须为 dev 或 release。");
                profile = args[i];
            }
            else if (args[i] == "--cache-dir")
            {
                if (cache is not null || ++i == args.Length || args[i].StartsWith('-'))
                    throw new ArgumentException("--cache-dir 需要一个目录，且只能指定一次。");
                cache = new NativeObjectCache(args[i]);
                timings?.TrackObjectCache(cache);
            }
            else if (args[i] == "--export")
            {
                if (++i == args.Length) throw new ArgumentException("--export 需要 name=Full.Type.Method。");
                var parts = args[i].Split('=');
                if (parts.Length != 2 || parts.Any(string.IsNullOrWhiteSpace))
                    throw new ArgumentException("--export 需要 name=Full.Type.Method。");
                exports.Add(new(parts[0], parts[1]));
            }
            else if (args[i].StartsWith('-')) throw new ArgumentException($"未知选项 {args[i]}。");
            else
            {
                var path = Path.GetFullPath(args[i]);
                if (!Path.GetExtension(path).Equals(".sp", StringComparison.OrdinalIgnoreCase) && !IsProject(path))
                    throw new ArgumentException($"输入必须为 .sp 文件或单个 .spproj 项目：{path}");
                inputs.Add(path);
            }
        }
        if (inputs.Count == 0)
            using (timings?.Measure("project.discover")) inputs.Add(SharpestProject.FindInDirectory(Directory.GetCurrentDirectory()));
        if (inputs.Any(IsProject) && inputs.Count != 1)
            throw new ArgumentException(".spproj 项目必须单独指定，不能混入源码列表或其他项目。");
        SharpestProject? project = null;
        if (IsProject(inputs[0]))
            using (timings?.Measure("project.load")) project = SharpestProject.Load(inputs[0]);
        var isLibrary = project?.IsLibrary ?? (command == "build-library");
        if (project is not null && command == "build-library" && !isLibrary)
            throw new ArgumentException("build-library 需要 OutputType=Library 的项目。");
        if (isLibrary && command is "run" or "interpret")
            throw new ArgumentException("Library 项目不能直接 run 或 interpret；请使用原生导出函数。");
        if (exports.Count != 0 && command != "build-library" && !(command == "build" && isLibrary))
            throw new ArgumentException("--export 只用于 build-library 或 Library 项目的 build。");
        if (project is not null) exports.InsertRange(0, project.Exports);
        profile ??= project?.Profile ?? "dev";
        var optimize = profile == "release";
        if (cache is not null && command is not ("build" or "build-library" or "run"))
            throw new ArgumentException("--cache-dir 只用于 build/build-library/run。");
        var sources = new List<SourceFile>();
        foreach (var path in project?.SourcePaths ?? inputs)
            using (timings?.Measure("source.read")) sources.Add(new(path, await File.ReadAllTextAsync(path)));
        var stopwatch = Stopwatch.StartNew();
        var compilation = isLibrary
            ? Compilation.CreateLibraryWithTimings(timings, sources.ToArray())
            : Compilation.CreateWithTimings(timings, sources.ToArray());
        foreach (var diagnostic in compilation.Diagnostics) Console.Error.WriteLine(diagnostic);
        if (!compilation.Success) return 1;
        if (isLibrary)
        {
            try { compilation.ValidateNativeExports(exports); }
            catch (ArgumentException error) when (project is not null)
            { throw new ArgumentException($"{project.ProjectPath}: {error.Message}", error); }
        }
        switch (command)
        {
            case "check":
                Console.WriteLine($"检查通过：{sources.Count} 个文件。");
                return 0;
            case "interpret":
                Console.InputEncoding = new System.Text.UTF8Encoding(false, true);
                Console.WriteLine(compilation.Interpret(programArguments, output: Console.Out, error: Console.Error, input: Console.In));
                return 0;
            case "emit-llvm":
                Console.Write(isLibrary ? compilation.EmitLibraryLlvm(exports) : compilation.EmitLlvm());
                return 0;
            case "layout":
                if (compilation.Lir!.LayoutTypes.Contains(TypeSymbol.String))
                    Console.WriteLine("string: size=16, align=8, data=0, byteLength=8 (i32), capacity=12 (i32), Copy=False, default=empty");
                foreach (var variant in compilation.Lir!.LayoutTypes.OfType<VariantTypeSymbol>())
                {
                    var layout = TargetLayout.Get(variant);
                    var encoding = TargetLayout.GetVariant(variant);
                    Console.WriteLine($"variant {variant}: size={layout.Size}, align={layout.Alignment}, Copy={variant.IsCopy}, default={variant.HasDefaultValue}, " +
                        (encoding.Niche is { } niche
                            ? $"niche={(niche.Scalar.Bytes == 8 ? "ptr" : "i8")}@{niche.Scalar.Offset}={niche.Scalar.Value}, dataTag={niche.DataTag}, otherPayload={niche.OtherOffset}"
                            : $"tag=0 (i8), payload={encoding.PayloadOffset}"));
                }
                foreach (var array in compilation.Lir!.Functions.SelectMany(f => f.Slots).Select(s => s.Type)
                    .Concat(compilation.Hir!.Types.SelectMany(t => t.Fields).Select(f => f.Type)).OfType<SequenceTypeSymbol>().Distinct())
                {
                    var layout = TargetLayout.Get(array);
                    var element = TargetLayout.Get(array.ElementType);
                    if (array is ListTypeSymbol)
                    {
                        Console.WriteLine($"list {array}: size={layout.Size}, align={layout.Alignment}, data=0, count=8 (i32), capacity=12 (i32), elementSize={element.Size}, elementAlign={element.Alignment}");
                        continue;
                    }
                    Console.WriteLine($"{(array is SpanTypeSymbol ? "view" : "array")} {array}: size={layout.Size}, align={layout.Alignment}, data=0, length=8 (i32), elementSize={element.Size}, elementAlign={element.Alignment}");
                }
                foreach (var iterator in compilation.Lir!.Functions.SelectMany(f => f.Slots).Select(s => s.Type)
                    .Concat(compilation.Hir!.Types.SelectMany(t => t.Fields).Select(f => f.Type)).OfType<IteratorTypeSymbol>().Distinct())
                {
                    var layout = TargetLayout.Get(iterator);
                    var element = TargetLayout.Get(iterator.ElementType);
                    Console.WriteLine($"iterator {iterator}: size={layout.Size}, align={layout.Alignment}, data=0, length=8 (i32), next=12 (i32), elementSize={element.Size}, elementAlign={element.Alignment}");
                }
                foreach (var type in compilation.Hir!.Types.Where(t => !t.IsStatic))
                {
                    var layout = type.IsStruct ? TargetLayout.Get(type) : TargetLayout.GetObjectPayload(type);
                    if (!type.IsStruct)
                    {
                        var handle = TargetLayout.Get(type);
                        Console.WriteLine($"class {type.FullName} handle: size={handle.Size}, align={handle.Alignment}");
                    }
                    Console.WriteLine($"{(type.IsStruct ? "struct" : "class payload")} {type.FullName}: size={layout.Size}, align={layout.Alignment}, Copy={type.IsCopy}, default={type.HasDefaultValue}");
                    foreach (var field in layout.Fields)
                        Console.WriteLine($"  +{field.Offset} {field.Field.Type} {field.Field.Name}");
                }
                return 0;
            default:
                if (isLibrary)
                {
                    output ??= project?.DefaultOutputPath(profile) ?? Path.Combine("artifacts", Path.GetFileNameWithoutExtension(sources[0].Path) + ".dll");
                    var library = await NativeBuild.BuildLibraryAsync(compilation, output, exports, optimize, cache: cache);
                    Console.WriteLine($"已生成 {library.LibraryPath}（{stopwatch.Elapsed.TotalMilliseconds:F0} ms）。");
                    PrintCacheStatus(cache);
                    return 0;
                }
                output ??= project?.DefaultOutputPath(profile) ?? Path.Combine("artifacts", Path.GetFileNameWithoutExtension(sources[0].Path) + ".exe");
                var result = await NativeBuild.BuildAsync(compilation, output, optimize, cache: cache);
                Console.WriteLine($"已生成 {result.ExecutablePath}（{stopwatch.Elapsed.TotalMilliseconds:F0} ms）。");
                PrintCacheStatus(cache);
                if (command == "build") return 0;
                ProcessResult execution;
                using (timings?.Measure("program.execute"))
                    execution = await ProcessRunner.RunAsync(result.ExecutablePath, programArguments);
                Console.Write(execution.StandardOutput);
                Console.Error.Write(execution.StandardError);
                return execution.ExitCode;
        }
    }
    catch (ArgumentException exception) { Console.Error.WriteLine(exception.Message); return 64; }
    catch (SharpestPanicException exception) { Console.Error.WriteLine($"panic: {exception.Message}"); return 70; }
    catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or
        InvalidOperationException or PlatformNotSupportedException or System.ComponentModel.Win32Exception or
        DllNotFoundException or EntryPointNotFoundException or BadImageFormatException or TimeoutException)
    {
        Console.Error.WriteLine($"SHP9001: {exception.Message}");
        return 2;
    }
}

static bool IsProject(string path) => Path.GetExtension(path).Equals(".spproj", StringComparison.OrdinalIgnoreCase);

static void PrintCacheStatus(NativeObjectCache? cache)
{
    if (cache is null) return;
    var report = cache.Report;
    Console.WriteLine($"native-object-cache: {report.Reason}; hits={report.Hits}; misses={report.Misses}; stored={report.Stored}; store-failure={report.StoreFailure ?? "none"}");
}

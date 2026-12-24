using System.Text.Json;
using Sharpest.Compiler;
using Sharpest.StackProbes;

if (args.Length != 2) throw new ArgumentException("Supply a new evidence directory and a Rust binary directory.");
var root = Path.GetFullPath(args[0]);
if (Directory.Exists(root)) throw new ArgumentException("Evidence directory already exists.");
Directory.CreateDirectory(root);
var observations = new List<object>();
foreach (var optimize in new[] { false, true })
{
    var mode = optimize ? "O2" : "O0";
    var directory = Path.Combine(root, mode);
    Directory.CreateDirectory(directory);
    foreach (var depth in new[] { 254, 255 })
    {
        var source = Probe.DeepSource(depth);
        await File.WriteAllTextAsync(Path.Combine(directory, $"nested-{depth}.sp"), source);
        var compilation = Compilation.Create(new SourceFile("nested.sp", source));
        var executable = await NativeBuild.BuildAsync(compilation, Path.Combine(directory, $"nested-{depth}.exe"), optimize);
        var process = await ProcessRunner.RunAsync(executable.ExecutablePath, []);
        if (process.ExitCode != 7) throw new InvalidOperationException(process.ToString());
        await NativeBuild.BuildLibraryAsync(compilation, Path.Combine(directory, $"nested-{depth}.dll"),
            [new("run", "Program.Main")], optimize);
        observations.Add(new { Kind = "SharpestSource", Mode = mode, Depth = depth, HIR = compilation.Interpret(), process.ExitCode });
    }
    var dll = Path.Combine(directory, "sharpest.dll");
    await Probe.BuildBackendAsync(dll, optimize);
    foreach (var implementation in new[] { "Sharpest", "Rust" })
    {
        var binary = implementation == "Sharpest" ? dll : Path.Combine(Path.GetFullPath(args[1]), mode, "rust.dll");
        var outputs = Probe.Call(binary);
        for (var index = 0; index < outputs.Length; index++)
        {
            var expected = Probe.Expected(Probe.Arguments[index]);
            if (outputs[index] != expected) throw new InvalidOperationException("Backend result mismatch.");
            observations.Add(new { Kind = "Backend", Implementation = implementation, Mode = mode,
                Arguments = Probe.Arguments[index], Expected = expected, Actual = outputs[index] });
        }
    }
    var exe = Path.Combine(directory, "observer.exe");
    await Probe.BuildBackendAsync(exe, optimize);
    var result = await ProcessRunner.RunAsync(exe, []);
    await File.WriteAllTextAsync(Path.Combine(directory, "observer.stdout.txt"), result.StandardOutput);
    observations.Add(new { Kind = "StackGrowth", Mode = mode, result.ExitCode, result.StandardOutput, result.StandardError });
    if (result.ExitCode != 0) throw new InvalidOperationException(result.ToString());
}
await File.WriteAllTextAsync(Path.Combine(root, "observations.json"), JsonSerializer.Serialize(observations, new JsonSerializerOptions { WriteIndented = true }));
Console.WriteLine(root);

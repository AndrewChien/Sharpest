using System.Runtime.InteropServices;
using Sharpest.Compiler;

namespace Sharpest.StackProbes;

internal static class Probe
{
    internal static readonly int[][] Arguments =
    [
        [0, 0, 0, 0, 0, 0], [1, 2, 3, 5, 7, 11], [-1, -2, -3, -5, -7, -11],
        [int.MinValue, int.MaxValue, -1, 0, 1, 17],
        [int.MaxValue, int.MinValue, 13, -17, 19, -23],
        [123456789, 2, 3, 5, 7, 11]
    ];

    internal static int Expected(int[] a) => unchecked(a[0]+3*a[1]+5*a[2]+7*a[3]+11*a[4]+13*a[5]+7);

    internal static string DeepSource(int depth)
    {
        var type = "Option<bool>";
        var value = type+".None";
        for (var level = 2; level <= depth; level++)
        {
            type = "Option<"+type+">";
            value = type+".Some("+value+")";
        }
        var unwrapped = "a"+string.Concat(Enumerable.Repeat(".Unwrap()", depth-1));
        return "static class Program { public static int Main() { var a="+value+"; "+type+
            " b=default; return b.IsNone && "+unwrapped+".IsNone ? 7 : 0; } }";
    }

    internal static async Task BuildBackendAsync(string path, bool optimize)
    {
        var library = Path.GetExtension(path) == ".dll";
        var inputs = Path.Combine(AppContext.BaseDirectory, "StackProbeInputs");
        var ir = await File.ReadAllTextAsync(Path.Combine(inputs, "probe.ll"));
        if (!library) ir += "\n"+await File.ReadAllTextAsync(Path.Combine(inputs, "observer.ll"));
        var toolchain = NativeToolchain.Discover();
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        await File.WriteAllTextAsync(Path.ChangeExtension(path, ".ll"), ir);
        var obj = Path.ChangeExtension(path, ".obj");
        NativeLlvm.EmitObject(ir, obj, optimize, codegenIrPath: Path.ChangeExtension(path, ".codegen.ll"));
        var arguments = new List<string>
        {
            "/nologo", "/machine:x64", "/nodefaultlib", "/opt:ref", "/opt:icf", "/Brepro", $"/out:{path}",
            obj, toolchain.Kernel32Path, toolchain.RuntimeLibraryPath!
        };
        if (library) arguments.AddRange(["/dll", "/noentry", "/export:probe", $"/implib:{Path.ChangeExtension(path, ".lib")}"]);
        else arguments.AddRange(["/subsystem:console", "/entry:sharpest_entry"]);
        var linked = await ProcessRunner.RunAsync(toolchain.LinkerPath, arguments);
        if (linked.ExitCode != 0) throw new InvalidOperationException(linked.StandardOutput+linked.StandardError);
    }

    internal static int[] Call(string path)
    {
        var handle = NativeLibrary.Load(path);
        try
        {
            var run = Marshal.GetDelegateForFunctionPointer<Run>(NativeLibrary.GetExport(handle, "probe"));
            return Arguments.Select(a => run(a[0], a[1], a[2], a[3], a[4], a[5])).ToArray();
        }
        finally { NativeLibrary.Free(handle); }
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Run(int seed, int a, int b, int c, int d, int e);
}

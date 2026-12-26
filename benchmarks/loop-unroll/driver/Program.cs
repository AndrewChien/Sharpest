using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Loader;
using System.Security.Cryptography;
using System.Text.Json;

// A separate process confines LLVM's global diagnostic options to this build.
var separator = args.Length == 0 ? -1 : Array.IndexOf(args, "--", 1);
if (args.Length < 3 || separator < 1)
    throw new ArgumentException("Driver <sharpest.dll> <LLVM options...> -- <Sharpest arguments...>");
var cli = Path.GetFullPath(args[0]);
var resolver = new AssemblyDependencyResolver(cli);
AssemblyLoadContext.Default.Resolving += (_, name) => resolver.ResolveAssemblyToPath(name) is { } path
    ? AssemblyLoadContext.Default.LoadFromAssemblyPath(path) : null;
AssemblyLoadContext.Default.ResolvingUnmanagedDll += (_, name) => resolver.ResolveUnmanagedDllToPath(name) is { } path
    ? NativeLibrary.Load(path) : 0;
var llvmPath = resolver.ResolveUnmanagedDllToPath("libLLVM")
    ?? throw new InvalidOperationException("The supplied CLI must resolve libLLVM.");
var llvm = NativeLibrary.Load(llvmPath);
var version = Marshal.GetDelegateForFunctionPointer<GetVersion>(NativeLibrary.GetExport(llvm, "LLVMGetVersion"));
version(out var major, out var minor, out var patch);
if ((major, minor, patch) != (20u, 1u, 2u)) throw new InvalidOperationException("LLVM 20.1.2 is required.");
Console.Error.WriteLine(JsonSerializer.Serialize(new
{
    Cli = cli, Llvm = llvmPath, Version = $"{major}.{minor}.{patch}",
    LlvmSha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(llvmPath))),
    Options = args[1..separator]
}));
var parse = Marshal.GetDelegateForFunctionPointer<ParseOptions>(NativeLibrary.GetExport(llvm, "LLVMParseCommandLineOptions"));
var options = new[] { "sharpest-unroll-study" }.Concat(args[1..separator]).ToArray();
parse(options.Length, options, "Sharpest diagnostic build options");
var entry = AssemblyLoadContext.Default.LoadFromAssemblyPath(cli).EntryPoint
    ?? throw new InvalidOperationException("CLI entry point is missing.");
try
{
    var result = entry.Invoke(null, [args[(separator + 1)..]]);
    return result is Task<int> task ? await task : result is int code ? code
        : throw new InvalidOperationException("Unsupported CLI entry point.");
}
catch (TargetInvocationException error) when (error.InnerException is not null)
{
    System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error.InnerException).Throw();
    throw;
}

[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
delegate void GetVersion(out uint major, out uint minor, out uint patch);

[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
delegate void ParseOptions(int count,
    [In, MarshalAs(UnmanagedType.LPArray, ArraySubType = UnmanagedType.LPStr, SizeParamIndex = 0)] string[] arguments,
    [MarshalAs(UnmanagedType.LPStr)] string overview);

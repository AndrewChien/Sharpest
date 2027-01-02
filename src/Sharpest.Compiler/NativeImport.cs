namespace Sharpest.Compiler;

internal sealed record NativeImport(string Library, string EntryPoint)
{
    internal static IReadOnlyList<FunctionSymbol> Functions(LirProgram program) => program.Functions.SelectMany(function => function.Blocks)
        .SelectMany(block => block.Instructions).OfType<LirCall>().Select(call => call.Function)
        .Where(function => function.NativeImport is not null).DistinctBy(function => function.Id).ToArray();

    internal static string? RuntimeLibrary(string name) => name switch
    {
        "CommandLineToArgvW" => "shell32.dll",
        "ExitProcess" or "GetStdHandle" or "GetConsoleMode" or "MultiByteToWideChar" or "WideCharToMultiByte" or
        "GetProcessHeap" or "HeapAlloc" or "HeapFree" or "HeapReAlloc" or "ReadFile" or "ReadConsoleW" or
        "GetLastError" or "WriteFile" or "WriteConsoleW" or "GetCommandLineW" or "LocalFree" or "lstrlenW" => "kernel32.dll",
        _ => null
    };
}

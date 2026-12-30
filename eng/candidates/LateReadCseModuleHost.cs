using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;

if (args.Length != 3) throw new ArgumentException("<static|reusable> <library> <new-records>");
string kind = args[0], path = Path.GetFullPath(args[1]);
nint module = NativeLibrary.Load(path);
try
{
    char[] loaded = new char[32768];
    uint length = GetModuleFileNameW(module, loaded, loaded.Length);
    if (length == 0 || !string.Equals(new string(loaded, 0, (int)length), path, StringComparison.OrdinalIgnoreCase))
        throw new InvalidOperationException("Actual loaded module path.");
    string name = kind == "static" ? "distance" : kind == "reusable" ? "check" : throw new ArgumentException("kind");
    nint address = NativeLibrary.GetExport(module, name);
    using var records = new FileStream(args[2], FileMode.CreateNew, FileAccess.Write);
    object report;
    if (kind == "static")
    {
        var result = FastenshteinProbe.Run(path, "Sharpest", records);
        report = new { result.Inputs, result.ResultsSHA256, Guards = FastenshteinProbe.Guards(path), Aliases = FastenshteinProbe.Aliases(path) };
    }
    else
    {
        var check = Marshal.GetDelegateForFunctionPointer<Check>(address);
        int index = 0;
        using var writer = new BinaryWriter(records, System.Text.Encoding.UTF8, leaveOpen: true);
        foreach (var (a, b) in FastenshteinProbe.Inputs())
        {
            char[] beforeA = (char[])a.Clone(), beforeB = (char[])b.Clone();
            int expected = Fastenshtein.Levenshtein.Distance(new string(a), new string(b));
            var x = GCHandle.Alloc(a, GCHandleType.Pinned);
            var y = GCHandle.Alloc(b, GCHandleType.Pinned);
            int status;
            try { status = check(x.AddrOfPinnedObject(), a.Length, y.AddrOfPinnedObject(), b.Length, expected, 3); }
            finally { y.Free(); x.Free(); }
            if (status != 0 || !a.SequenceEqual(beforeA) || !b.SequenceEqual(beforeB))
                throw new InvalidOperationException("Reusable result or input " + index);
            writer.Write(index++); writer.Write(expected); writer.Write(status);
        }
        int rejected = check(0, 0, 0, 0, 1, 3);
        if (rejected != 2) throw new InvalidOperationException("Bad expected-distance control.");
        report = new { Inputs = index, Rounds = 3, Rejected = rejected };
    }
    records.Flush();
    Console.WriteLine(JsonSerializer.Serialize(new {
        Success = true, Runtime = Environment.Version.ToString(), Kind = kind, Path = path,
        LibrarySha256 = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path))),
        Base = (long)module, Export = (long)address, Report = report
    }));
}
finally { NativeLibrary.Free(module); }

[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
delegate int Check(nint a, int n, nint b, int m, int expected, int rounds);

partial class Program
{
    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint GetModuleFileNameW(nint module, [Out] char[] path, int capacity);
}

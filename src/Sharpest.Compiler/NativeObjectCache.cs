using System.Buffers.Binary;
using System.ComponentModel;
using System.Diagnostics;
using System.IO.Hashing;
using System.Security.Cryptography;
using System.Text;

namespace Sharpest.Compiler;

public sealed record NativeObjectCacheReport(bool Enabled, string Reason, string? Key,
    int Hits, int Misses, bool Stored, string? StoreFailure)
{
    public string Kind => "native-object";
}

// One instance per sequential native build; separate instances can share the directory.
// This is a trusted local artifact cache, not an authentication mechanism for third-party objects.
public sealed class NativeObjectCache(string directoryPath)
{
    internal static readonly NativeObjectCacheReport Disabled = new(false, "disabled", null, 0, 0, false, null);
    public string DirectoryPath { get; } = Path.GetFullPath(directoryPath);
    public NativeObjectCacheReport Report { get; private set; } = new(true, "not-reached", null, 0, 0, false, null);
    private string? key;
    internal bool CanStore => key is not null;

    internal void Reset()
    {
        key = null;
        Report = new(true, "not-reached", null, 0, 0, false, null);
    }

    internal bool TryRestore(string ir, bool optimize, string cpu, string features, string? passes,
        string outputPath, string? codegenIrPath)
    {
        key = null;
        Report = new(true, "identity-unavailable", null, 0, 1, false, null);
        try
        {
            using var process = Process.GetCurrentProcess();
            var modules = process.Modules.Cast<ProcessModule>()
                .Where(m => m.ModuleName.Equals("libLLVM.dll", StringComparison.OrdinalIgnoreCase)).ToArray();
            if (modules.Length != 1) return false;
            var compiler = typeof(NativeLlvm).Assembly;
            if (string.IsNullOrEmpty(compiler.Location)) return false;
            key = ComputeKey(ir, optimize, cpu, features, passes, compiler.Location,
                compiler.ManifestModule.ModuleVersionId, modules[0].FileName);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or Win32Exception)
        {
            return false;
        }

        Report = new(true, "not-found", key, 0, 1, false, null);
        if (!File.Exists(FilePath(".entry"))) return false;
        byte[] bytes, snapshot;
        try
        {
            var entry = File.ReadAllBytes(FilePath(".entry"));
            if (entry.Length != 100 || BinaryPrimitives.ReadInt32LittleEndian(entry) != 1 ||
                !entry.AsSpan(4, 32).SequenceEqual(Convert.FromHexString(key)))
            {
                Report = Report with { Reason = "corrupt" };
                return false;
            }
            bytes = File.ReadAllBytes(FilePath(".obj"));
            snapshot = File.ReadAllBytes(FilePath(".codegen.ll"));
            if (!SHA256.HashData(bytes).AsSpan().SequenceEqual(entry.AsSpan(36, 32)) ||
                !SHA256.HashData(snapshot).AsSpan().SequenceEqual(entry.AsSpan(68, 32)))
            {
                Report = Report with { Reason = "corrupt" };
                return false;
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Report = Report with { Reason = "unavailable" };
            return false;
        }
        // Restore the verified bytes, not a second read susceptible to concurrent publication.
        // Output errors retain normal build failure semantics instead of becoming cache misses.
        Report = new(true, "hit", key, 1, 0, false, null);
        File.WriteAllBytes(outputPath, bytes);
        if (codegenIrPath is not null) File.WriteAllBytes(codegenIrPath, snapshot);
        return true;
    }

    internal void Store(string outputPath, byte[] snapshot)
    {
        if (key is null) return;
        var temporary = Path.Combine(DirectoryPath, key + "." + Guid.NewGuid().ToString("N"));
        var suffixes = new[] { ".obj", ".codegen.ll", ".entry" };
        try
        {
            Directory.CreateDirectory(DirectoryPath);
            var bytes = File.ReadAllBytes(outputPath);
            File.WriteAllBytes(temporary + ".obj", bytes);
            File.WriteAllBytes(temporary + ".codegen.ll", snapshot);
            var entry = new byte[100];
            BinaryPrimitives.WriteInt32LittleEndian(entry, 1);
            Convert.FromHexString(key).CopyTo(entry, 4);
            SHA256.HashData(bytes).CopyTo(entry, 36);
            SHA256.HashData(snapshot).CopyTo(entry, 68);
            File.WriteAllBytes(temporary + ".entry", entry);
            // Publish the manifest last. Incomplete/concurrent sets are rejected by their hashes.
            foreach (var suffix in suffixes) File.Move(temporary + suffix, FilePath(suffix), overwrite: true);
            Report = Report with { Stored = true };
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Report = Report with { StoreFailure = "io-error" };
        }
        finally
        {
            foreach (var suffix in suffixes)
                try { File.Delete(temporary + suffix); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }
    }

    private string FilePath(string suffix) => Path.Combine(DirectoryPath, key + suffix);
    internal static string ComputeKey(string ir, bool optimize, string cpu, string features, string? passes,
        string compilerPath, Guid compilerModule, string llvmPath)
    {
        // Read the actual toolchain contents every time, including same-size/same-timestamp replacements.
        // This non-cryptographic fingerprint is only for a trusted local cache.
        using var stream = File.OpenRead(llvmPath);
        var llvmHash = new XxHash128();
        llvmHash.Append(stream);
        using var input = new MemoryStream();
        using var writer = new BinaryWriter(input, Encoding.UTF8, leaveOpen: true);
        writer.Write(1);
        writer.Write(HashFile(compilerPath));
        writer.Write(compilerModule.ToByteArray());
        writer.Write(llvmHash.GetCurrentHash());
        writer.Write("x86_64-pc-windows-msvc");
        writer.Write(cpu);
        writer.Write(features);
        writer.Write(optimize);
        writer.Write(passes is not null);
        if (passes is not null) writer.Write(passes);
        writer.Write(SHA256.HashData(Encoding.UTF8.GetBytes(ir)));
        return Hash(input.ToArray());
    }
    private static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));
    private static string HashFile(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream));
    }
}

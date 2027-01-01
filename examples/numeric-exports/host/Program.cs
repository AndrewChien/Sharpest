using System.Runtime.InteropServices;

if (args.Length != 1) throw new ArgumentException("请提供 numeric-exports.dll 路径。");
var module = NativeLibrary.Load(Path.GetFullPath(args[0]));
try
{
    var scale = Marshal.GetDelegateForFunctionPointer<Scale>(NativeLibrary.GetExport(module, "scale"));
    var combine = Marshal.GetDelegateForFunctionPointer<Combine>(NativeLibrary.GetExport(module, "combine"));
    var echo = Marshal.GetDelegateForFunctionPointer<EchoCodeUnit>(NativeLibrary.GetExport(module, "echo_code_unit"));
    double scaled = scale(-4294967297L, 0.5f, 1.25);
    ulong combined = combine(0xfedcba9876543210ul, 0xdeadbeefu);
    ushort codeUnit = echo(0xd800);
    if (scaled != -2147483647.25 || combined != (0xfedcba9876543210ul ^ 0xdeadbeeful) || codeUnit != 0xd800)
        throw new InvalidOperationException("数值 C ABI 调用结果不匹配。");
    Console.WriteLine($"scale={scaled}; combine=0x{combined:x16}; code-unit=0x{codeUnit:x4}");
}
finally { NativeLibrary.Free(module); }

[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
delegate double Scale(long value, float gain, double offset);
[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
delegate ulong Combine(ulong high, uint low);
[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
delegate ushort EchoCodeUnit(ushort value);

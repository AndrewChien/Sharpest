using System.Runtime.InteropServices;

if (args.Length != 1) throw new ArgumentException("请提供 numeric-outputs.dll 路径。");
var module = NativeLibrary.Load(Path.GetFullPath(args[0]));
try
{
    var divide = Marshal.GetDelegateForFunctionPointer<Divide>(NativeLibrary.GetExport(module, "divide"));
    var bounds = Marshal.GetDelegateForFunctionPointer<Bounds>(NativeLibrary.GetExport(module, "bounds"));
    const long dividend = -7500000005000000000L, divisor = 3000000001L;
    long quotient = divide(dividend, divisor, out long remainder);
    if (quotient != -2500000000L || remainder != -2500000000L || quotient * divisor + remainder != dividend)
        throw new InvalidOperationException("64 位商/余数不匹配。");
    double[] values = [1.5, -2, 3];
    var pin = GCHandle.Alloc(values, GCHandleType.Pinned);
    double min, max;
    try
    {
        if (bounds(pin.AddrOfPinnedObject(), values.Length, out min, out max) != 1 || min != -2 || max != 3 ||
            !values.SequenceEqual(new double[] { 1.5, -2, 3 }))
            throw new InvalidOperationException("浮点范围输出不匹配。");
    }
    finally { pin.Free(); }
    if (bounds(0, 0, out double emptyMin, out double emptyMax) != 0 || !double.IsNaN(emptyMin) || !double.IsNaN(emptyMax))
        throw new InvalidOperationException("空范围输出不匹配。");
    Console.WriteLine($"quotient={quotient}; remainder={remainder}; min={min}; max={max}; empty=ok");
}
finally { NativeLibrary.Free(module); }

[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
delegate long Divide(long dividend, long divisor, out long remainder);
[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
delegate int Bounds(nint values, int length, out double min, out double max);

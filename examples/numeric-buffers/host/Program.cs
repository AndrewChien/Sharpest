using System.Runtime.InteropServices;

if (args.Length != 1) throw new ArgumentException("请提供 numeric-buffers.dll 路径。");
var module = NativeLibrary.Load(Path.GetFullPath(args[0]));
try
{
    var scale = Marshal.GetDelegateForFunctionPointer<Scale>(NativeLibrary.GetExport(module, "scale"));
    float[] source = [1.5f, -2f, 3f];
    double[] destination = [-1234, -1234, -1234, -1234, -1234];
    var inputPin = GCHandle.Alloc(source, GCHandleType.Pinned);
    var outputPin = GCHandle.Alloc(destination, GCHandleType.Pinned);
    try
    {
        double sum = scale(inputPin.AddrOfPinnedObject(), source.Length, outputPin.AddrOfPinnedObject(), destination.Length,
            2.0, 0.5f, out int written);
        if (sum != 6.5 || written != 3 || !source.SequenceEqual(new float[] { 1.5f, -2f, 3f }) ||
            !destination.SequenceEqual(new double[] { 3.5, -3.5, 6.5, -1234, -1234 }))
            throw new InvalidOperationException("数值缓冲区调用结果不匹配。");
        double[] beforeFailure = (double[])destination.Clone();
        double failure = scale(inputPin.AddrOfPinnedObject(), source.Length, outputPin.AddrOfPinnedObject(), 2,
            2.0, 0.5f, out written);
        if (!double.IsNaN(failure) || written != 0 || !destination.SequenceEqual(beforeFailure))
            throw new InvalidOperationException("容量失败未保持目标。");
        if (scale(0, 0, 0, 0, 2.0, 0.5f, out written) != 0 || written != 0)
            throw new InvalidOperationException("空视图结果不匹配。");
        Console.WriteLine($"sum={sum}; values=[{string.Join(", ", destination.Take(3))}]; capacity-failure=ok; empty=ok");
    }
    finally { outputPin.Free(); inputPin.Free(); }
}
finally { NativeLibrary.Free(module); }

[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
delegate double Scale(nint source, int length, nint destination, int capacity, double gain, float offset, out int written);

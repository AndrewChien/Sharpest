using System;
using System.Runtime.InteropServices;

public static class ListInsertRangeProbe
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Insert(nint source, int length, nint output, int capacity, int initialCapacity, int index);

    public static string Verify(string path)
    {
        var handle = NativeLibrary.Load(path);
        try
        {
            var insert = Marshal.GetDelegateForFunctionPointer<Insert>(NativeLibrary.GetExport(handle, "insert"));
            var seed = new[] { 1, 2, 9 };
            foreach (var length in new[] { 0, 1, 17, 129 })
            foreach (var index in new[] { 0, 1, 3 })
            foreach (var reserve in new[] { false, true })
            {
                var input = new int[length];
                for (int i = 0; i < length; i++) input[i] = i * 3 - 4;
                var output = new int[length + seed.Length + 2];
                Array.Fill(output, -1234567);
                var source = Marshal.AllocHGlobal(Math.Max(4, length * 4));
                var destination = Marshal.AllocHGlobal(output.Length * 4);
                try
                {
                    Marshal.Copy(input, 0, source, input.Length);
                    Marshal.Copy(output, 0, destination, output.Length);
                    var count = insert(source, length, destination + 4, length + 3, reserve ? length + 3 : 3, index);
                    Marshal.Copy(destination, output, 0, output.Length);
                    if (count != length + 3 || output[0] != -1234567 || output[output.Length - 1] != -1234567)
                        throw new Exception("length or guard mismatch");
                    for (int i = 0; i < count; i++)
                    {
                        int expected = i < index ? seed[i] : i < index + length ? input[i - index] : seed[i - length];
                        if (output[i + 1] != expected) throw new Exception("content mismatch");
                    }
                }
                finally { Marshal.FreeHGlobal(source); Marshal.FreeHGlobal(destination); }
            }
            return path + ": 24 fixed inputs, full output and canaries passed";
        }
        finally { NativeLibrary.Free(handle); }
    }
}

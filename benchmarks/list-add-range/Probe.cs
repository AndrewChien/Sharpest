using System;
using System.Runtime.InteropServices;

public static class ListAddRangeProbe
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Append(nint source, int length, nint output, int capacity, int initialCapacity);

    public static string Verify(string path)
    {
        var handle = NativeLibrary.Load(path);
        try
        {
            var append = Marshal.GetDelegateForFunctionPointer<Append>(NativeLibrary.GetExport(handle, "append"));
            foreach (var length in new[] { 0, 1, 17, 129 })
            foreach (var reserve in new[] { false, true })
            {
                var input = new int[length];
                for (int i = 0; i < length; i++) input[i] = i * 3 - 4;
                var output = new int[length * 2 + 2];
                Array.Fill(output, -1234567);
                var source = Marshal.AllocHGlobal(Math.Max(4, length * 4));
                var destination = Marshal.AllocHGlobal(output.Length * 4);
                try
                {
                    Marshal.Copy(input, 0, source, input.Length);
                    Marshal.Copy(output, 0, destination, output.Length);
                    var count = append(source, length, destination + 4, length * 2, reserve ? length * 2 : 0);
                    Marshal.Copy(destination, output, 0, output.Length);
                    if (count != length * 2 || output[0] != -1234567 || output[output.Length - 1] != -1234567)
                        throw new Exception("length or guard mismatch");
                    for (int batch = 0; batch < 2; batch++)
                    for (int i = 0; i < length; i++)
                        if (output[1 + batch * length + i] != input[i]) throw new Exception("content mismatch");
                }
                finally { Marshal.FreeHGlobal(source); Marshal.FreeHGlobal(destination); }
            }
            return path + ": 8 fixed inputs, full output and canaries passed";
        }
        finally { NativeLibrary.Free(handle); }
    }
}

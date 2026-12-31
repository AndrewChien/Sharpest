using System;
using System.Runtime.InteropServices;

public static class LocalFunctionCodegenProbe
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Fold(int value, int rounds);

    public static string Verify(string path)
    {
        var handle = NativeLibrary.Load(path);
        try
        {
            var fold = Marshal.GetDelegateForFunctionPointer<Fold>(NativeLibrary.GetExport(handle, "fold"));
            foreach (var value in new[] { int.MinValue, -7, 0, 4, int.MaxValue })
            foreach (var rounds in new[] { -1, 0, 1, 7, 31 })
            {
                var expected = value;
                for (int i = 0; i < rounds; i++) expected = unchecked(expected * 17 + 3);
                if (fold(value, rounds) != expected) throw new Exception("local function result mismatch");
            }
            return path + ": 25 fixed inputs, full int32 results passed";
        }
        finally { NativeLibrary.Free(handle); }
    }
}

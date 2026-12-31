using System;
using System.Runtime.InteropServices;

public static class SwitchViewCodegenProbe
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Read(int key, int index);

    public static string Verify(string path)
    {
        var handle = NativeLibrary.Load(path);
        try
        {
            var read = Marshal.GetDelegateForFunctionPointer<Read>(NativeLibrary.GetExport(handle, "read"));
            var values = new[] { new[] { 3, 5, 7, 9 }, new[] { 11, 13, 17, 19 }, new[] { 23, 29, 31, 37 } };
            foreach (var key in new[] { int.MinValue, -1, 0, 1, int.MaxValue })
            foreach (var index in new[] { int.MinValue, -1, 0, 1, 2, 3, 4, int.MaxValue })
            {
                var expected = index < 0 || index >= 4 ? -1 : values[key < 0 ? 0 : key == 0 ? 1 : 2][index];
                if (read(key, index) != expected) throw new Exception($"switch view mismatch: key={key}, index={index}");
            }
            return path + ": 40 fixed inputs, full int32 results passed";
        }
        finally { NativeLibrary.Free(handle); }
    }
}

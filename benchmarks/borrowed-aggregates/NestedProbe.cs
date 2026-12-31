using System;
using System.Runtime.InteropServices;

public static class NestedAggregateProbe
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Read(int key, int index);

    public static string Verify(string path)
    {
        var handle = NativeLibrary.Load(path);
        try
        {
            var read = Marshal.GetDelegateForFunctionPointer<Read>(NativeLibrary.GetExport(handle, "read"));
            foreach (var key in new[] { int.MinValue, -1, 0, 1, int.MaxValue })
            foreach (var index in new[] { int.MinValue, -1, 0, 1, 2, 3, 4, int.MaxValue })
            {
                var values = key == 0 ? new[] { 3, 5, 7, 9 } : new[] { 11, 13, 17, 19 };
                var expected = index < 0 || index >= 4 ? -1 : values[index] + (key == 0 ? 1 : 2) + 3;
                if (read(key, index) != expected) throw new Exception($"nested aggregate mismatch: key={key}, index={index}");
            }
            return path + ": 40 fixed inputs, full int32 results passed";
        }
        finally { NativeLibrary.Free(handle); }
    }
}

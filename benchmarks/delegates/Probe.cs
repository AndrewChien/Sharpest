using System;
using System.Runtime.InteropServices;

public static class DelegateCodegenProbe
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Select(int selector, int value);

    public static string VerifyBorrowed(string path)
    {
        var handle = NativeLibrary.Load(path);
        try
        {
            var select = Marshal.GetDelegateForFunctionPointer<Select>(NativeLibrary.GetExport(handle, "callback_select"));
            foreach (var selector in new[] { int.MinValue, -1, 0, 1, int.MaxValue })
            foreach (var index in new[] { int.MinValue, -1, 0, 1, 2, 3, 4, int.MaxValue })
            {
                var values = selector == 0 ? new[] { 3 } : new[] { 7, 11, 13 };
                var expected = index < 0 || index >= values.Length ? -1 : values[index];
                if (select(selector, index) != expected) throw new Exception($"borrowed callback mismatch: selector={selector}, index={index}");
            }
            return path + ": 40 fixed inputs, full int32 results passed";
        }
        finally { NativeLibrary.Free(handle); }
    }

    public static string Verify(string path, bool identitySelection = false)
    {
        var handle = NativeLibrary.Load(path);
        try
        {
            var select = Marshal.GetDelegateForFunctionPointer<Select>(NativeLibrary.GetExport(handle, "callback_select"));
            foreach (var selector in new[] { 0, 1, -1 })
            foreach (var value in new[] { int.MinValue, -7, 0, 4, int.MaxValue })
            {
                var expected = identitySelection ? (selector == 0 ? value : 0)
                    : selector == 0 ? unchecked(value + 3) : unchecked(value * 2);
                if (select(selector, value) != expected) throw new Exception("callback result mismatch");
            }
            return path + ": 15 fixed inputs, full int32 results passed";
        }
        finally { NativeLibrary.Free(handle); }
    }
}

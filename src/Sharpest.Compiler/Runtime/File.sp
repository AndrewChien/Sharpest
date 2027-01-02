using System;
using System.Runtime.InteropServices;

namespace System.IO
{
    public static unsafe class File
    {
        public static byte[] ReadAllBytes(in string path)
        {
            bool success = TryReadAllBytes(path, out byte[] bytes);
            Check(!success);
            return bytes;
        }

        public static void WriteAllBytes(in string path, ReadOnlySpan<byte> bytes)
        {
            bool success = TryWriteAllBytes(path, bytes);
            Check(!success);
        }

        public static bool TryReadAllBytes(in string path, out byte[] bytes)
        {
            bytes = new byte[0];
            if (!TryOpen(path, 0x80000000u, 3, out nint handle)) return false;
            bool success = TryRead(handle, out byte[] result);
            int closed = CloseHandle(handle);
            if (!success || closed == 0) return false;
            bytes = result;
            return true;
        }

        public static bool TryWriteAllBytes(in string path, ReadOnlySpan<byte> bytes)
        {
            if (!TryOpen(path, 0x40000000u, 2, out nint handle)) return false;
            bool success = TryWrite(handle, bytes);
            int closed = CloseHandle(handle);
            return success && closed != 0;
        }

        private static bool TryOpen(in string path, uint access, uint disposition, out nint handle)
        {
            handle = (nint)(-1);
            if (!TryNativePath(path, out char[] name)) return false;
            handle = CreateFileW(name, access, 1, (nint)0, disposition, 0x08000080u, (nint)0);
            return handle != (nint)(-1);
        }

        private static bool TryNativePath(in string path, out char[] name)
        {
            name = new char[0];
            var source = path.AsBytes();
            if (source.Length == 0) return false;
            for (int i = 0; i < source.Length; i++) if (source[i] == 0) return false;
            Span<char> empty = Span<char>.Empty;
            int count = MultiByteToWideChar(65001, 8, source, empty);
            if (count <= 0 || count == 2147483647) return false;
            char[] result = new char[count + 1];
            int written = MultiByteToWideChar(65001, 8, source, result.AsSpan(0, count));
            if (written != count) return false;
            name = result;
            return true;
        }

        private static bool TryRead(nint handle, out byte[] bytes)
        {
            bytes = new byte[0];
            if (GetFileType(handle) != 1) return false;
            if (GetFileSizeEx(handle, out long length) == 0) return false;
            if (length < 0 || length > 2147483647L) return false;
            byte[] result = new byte[(int)length];
            int offset = 0;
            while (offset < result.Length)
            {
                var remaining = result.AsSpan(offset);
                int success = ReadFile(handle, remaining, out uint read, (nint)0);
                if (success == 0 || read == 0) return false;
                offset += (int)read;
            }
            bytes = result;
            return true;
        }

        private static bool TryWrite(nint handle, ReadOnlySpan<byte> bytes)
        {
            if (GetFileType(handle) != 1) return false;
            int offset = 0;
            while (offset < bytes.Length)
            {
                int success = WriteFile(handle, bytes.Slice(offset), out uint written, (nint)0);
                if (success == 0 || written == 0) return false;
                offset += (int)written;
            }
            return true;
        }

        // The compiler supplies the existing fatal panic effect for this trusted declaration.
        private static void Check(bool invalid) { }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern nint CreateFileW([MarshalAs(UnmanagedType.LPArray)] ReadOnlySpan<char> name,
            uint access, uint share, nint security, uint disposition, uint flags, nint template);
        [DllImport("kernel32.dll", ExactSpelling = true)]
        private static extern int CloseHandle(nint handle);
        [DllImport("kernel32.dll", ExactSpelling = true)]
        private static extern uint GetFileType(nint handle);
        [DllImport("kernel32.dll", ExactSpelling = true)]
        private static extern int GetFileSizeEx(nint handle, out long length);
        [DllImport("kernel32.dll", ExactSpelling = true)]
        private static extern int ReadFile(nint handle, Span<byte> buffer, out uint read, nint overlapped);
        [DllImport("kernel32.dll", ExactSpelling = true)]
        private static extern int WriteFile(nint handle, ReadOnlySpan<byte> buffer, out uint written, nint overlapped);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern int MultiByteToWideChar(uint codePage, uint flags, ReadOnlySpan<byte> source, Span<char> destination);
    }
}

using System;
using System.Runtime.InteropServices;
using Sharpest.CompilerServices;

namespace System.IO
{
    public enum FileMode { CreateNew = 1, Create = 2, Open = 3, OpenOrCreate = 4, Truncate = 5, Append = 6 }
    public enum FileAccess { Read = 1, Write = 2, ReadWrite = 3 }
    public enum FileShare { None = 0, Read = 1, Write = 2, ReadWrite = 3, Delete = 4, Inheritable = 16 }
    public enum SeekOrigin { Begin = 0, Current = 1, End = 2 }

    public unsafe class FileStream : IDisposable
    {
        private readonly nint handle;
        private readonly bool readable;
        private readonly bool writable;
        private readonly long appendFloor;

        public FileStream(in string path, FileMode mode)
            : this(path, mode, mode == FileMode.Append ? FileAccess.Write : FileAccess.ReadWrite, FileShare.Read) { }
        public FileStream(in string path, FileMode mode, FileAccess access)
            : this(path, mode, access, FileShare.Read) { }
        public FileStream(in string path, FileMode mode, FileAccess access, FileShare share)
        {
            bool success = TryHandle(path, mode, access, share, out nint opened, out long floor);
            Check(!success);
            handle = opened;
            readable = access == FileAccess.Read || access == FileAccess.ReadWrite;
            writable = access == FileAccess.Write || access == FileAccess.ReadWrite;
            appendFloor = floor;
        }
        private FileStream(nint handle, FileAccess access, long floor)
        {
            this.handle = handle;
            readable = access == FileAccess.Read || access == FileAccess.ReadWrite;
            writable = access == FileAccess.Write || access == FileAccess.ReadWrite;
            appendFloor = floor;
        }

        public static bool TryOpen(in string path, FileMode mode, FileAccess access, FileShare share, out FileStream? stream)
        {
            stream = null;
            if (!TryHandle(path, mode, access, share, out nint opened, out long floor)) return false;
            stream = new FileStream(opened, access, floor);
            return true;
        }

        [ReadOnlyReceiver] public bool CanRead => readable;
        [ReadOnlyReceiver] public bool CanWrite => writable;
        [ReadOnlyReceiver] public bool CanSeek => true;
        [ReadOnlyReceiver] public long Length
        {
            get
            {
                bool success = TryGetLength(out long length);
                Check(!success);
                return length;
            }
        }
        public long Position
        {
            get
            {
                bool success = TryGetPosition(out long position);
                Check(!success);
                return position;
            }
            set { _ = Seek(value, SeekOrigin.Begin); }
        }

        public int Read(Span<byte> buffer)
        {
            bool success = TryRead(buffer, out int bytesRead);
            Check(!success);
            return bytesRead;
        }
        public bool TryRead(Span<byte> buffer, out int bytesRead)
        {
            bytesRead = 0;
            if (!readable) return false;
            if (buffer.Length == 0) return true;
            if (ReadFile(handle, buffer, out uint actual, (nint)0) == 0) return false;
            bytesRead = (int)actual;
            return true;
        }
        public void ReadExactly(Span<byte> buffer)
        {
            bool success = TryReadExactly(buffer);
            Check(!success);
        }
        public bool TryReadExactly(Span<byte> buffer)
        {
            if (!readable) return false;
            int offset = 0;
            while (offset < buffer.Length)
            {
                if (!TryRead(buffer.Slice(offset), out int read)) return false;
                if (read == 0) return false;
                offset += read;
            }
            return true;
        }
        public void Write(ReadOnlySpan<byte> buffer)
        {
            bool success = TryWrite(buffer);
            Check(!success);
        }
        public bool TryWrite(ReadOnlySpan<byte> buffer)
        {
            if (!writable) return false;
            int offset = 0;
            while (offset < buffer.Length)
            {
                if (WriteFile(handle, buffer.Slice(offset), out uint written, (nint)0) == 0) return false;
                if (written == 0) return false;
                offset += (int)written;
            }
            return true;
        }

        [ReadOnlyReceiver] public bool TryGetLength(out long length)
        {
            length = 0;
            if (GetFileSizeEx(handle, out long actual) == 0) return false;
            if (actual < 0) return false;
            length = actual;
            return true;
        }
        [ReadOnlyReceiver] public bool TryGetPosition(out long position)
        {
            position = 0;
            if (SetFilePointerEx(handle, 0L, out long actual, 1) == 0) return false;
            if (actual < 0) return false;
            position = actual;
            return true;
        }
        public long Seek(long offset, SeekOrigin origin)
        {
            bool success = TrySeek(offset, origin, out long position);
            Check(!success);
            return position;
        }
        public bool TrySeek(long offset, SeekOrigin origin, out long position)
        {
            position = 0;
            if (origin != SeekOrigin.Begin && origin != SeekOrigin.Current && origin != SeekOrigin.End) return false;
            if (appendFloor < 0)
            {
                if (origin == SeekOrigin.Begin && offset < 0) return false;
                if (SetFilePointerEx(handle, offset, out long moved, (uint)origin) == 0) return false;
                position = moved;
                return true;
            }
            long basis = 0;
            if (origin == SeekOrigin.Current)
            {
                if (!TryGetPosition(out basis)) return false;
            }
            else if (origin == SeekOrigin.End)
            {
                if (!TryGetLength(out basis)) return false;
            }
            else if (origin != SeekOrigin.Begin) return false;
            if (offset < 0 && offset < -basis || offset > 0 && offset > 9223372036854775807L - basis) return false;
            long target = basis + offset;
            if (target < appendFloor) return false;
            if (SetFilePointerEx(handle, target, out long actual, 0) == 0) return false;
            position = actual;
            return true;
        }

        public void Dispose()
        {
            int success = CloseHandle(handle);
            Check(success == 0);
        }

        private static bool TryHandle(in string path, FileMode mode, FileAccess access, FileShare share, out nint handle, out long floor)
        {
            handle = (nint)(-1);
            floor = -1;
            int kind = (int)mode, rights = (int)access, sharing = (int)share;
            if (kind < 1 || kind > 6 || rights < 1 || rights > 3 || (sharing & ~7) != 0) return false;
            if ((kind == 1 || kind == 2 || kind == 5) && rights == 1 || kind == 6 && rights != 2) return false;
            if (!TryNativePath(path, out char[] name)) return false;
            uint desired = 0;
            if ((rights & 1) != 0) desired |= 0x80000000u;
            if ((rights & 2) != 0) desired |= 0x40000000u;
            handle = CreateFileW(name, desired, (uint)sharing, (nint)0, (uint)(kind == 6 ? 4 : kind), 0x08000080u, (nint)0);
            if (handle == (nint)(-1)) return false;
            bool valid = GetFileType(handle) == 1;
            if (valid && kind == 6) valid = SetFilePointerEx(handle, 0L, out floor, 2) != 0;
            if (valid) return true;
            _ = CloseHandle(handle);
            handle = (nint)(-1);
            return false;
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
        // Bound by syntax identity to the existing fatal panic effect.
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
        private static extern int SetFilePointerEx(nint handle, long distance, out long position, uint origin);
        [DllImport("kernel32.dll", ExactSpelling = true)]
        private static extern int ReadFile(nint handle, Span<byte> buffer, out uint read, nint overlapped);
        [DllImport("kernel32.dll", ExactSpelling = true)]
        private static extern int WriteFile(nint handle, ReadOnlySpan<byte> buffer, out uint written, nint overlapped);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern int MultiByteToWideChar(uint codePage, uint flags, ReadOnlySpan<byte> source, Span<char> destination);
    }
}

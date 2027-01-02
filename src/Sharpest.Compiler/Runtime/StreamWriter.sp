using System;

namespace System.IO
{
    public class StreamWriter : IDisposable
    {
        private FileStream stream;
        private byte[] buffer;
        private int count;
        private bool failed;

        public StreamWriter(in string path) : this(path, false) { }
        public StreamWriter(in string path, bool append)
            : this(new FileStream(path, append ? FileMode.Append : FileMode.Create, FileAccess.Write, FileShare.Read)) { }

        private StreamWriter(FileStream stream)
        {
            this.stream = stream;
            buffer = new byte[4096];
        }

        public static bool TryOpen(in string path, out StreamWriter? writer)
        {
            return TryOpen(path, false, out writer);
        }
        public static bool TryOpen(in string path, bool append, out StreamWriter? writer)
        {
            writer = null;
            if (!FileStream.TryOpen(path, append ? FileMode.Append : FileMode.Create,
                FileAccess.Write, FileShare.Read, out FileStream? opened)) return false;
            writer = new StreamWriter((FileStream)opened);
            return true;
        }

        public void Write(in string value)
        {
            bool success = TryWrite(value);
            Check(!success);
        }
        public bool TryWrite(in string value)
        {
            var bytes = value.AsBytes();
            return Append(bytes);
        }
        public void WriteLine()
        {
            bool success = TryWriteLine();
            Check(!success);
        }
        public void WriteLine(in string value)
        {
            bool success = TryWriteLine(value);
            Check(!success);
        }
        public bool TryWriteLine()
        {
            return Append([13, 10]);
        }
        public bool TryWriteLine(in string value)
        {
            if (!TryWrite(value)) return false;
            return TryWriteLine();
        }

        public void Flush()
        {
            bool success = TryFlush();
            Check(!success);
        }
        public bool TryFlush()
        {
            if (failed) return false;
            if (count == 0) return true;
            bool success = stream.TryWrite(buffer.AsSpan(0, count));
            count = 0;
            if (!success) failed = true;
            return success;
        }

        private bool Append(ReadOnlySpan<byte> bytes)
        {
            if (failed) return false;
            int offset = 0;
            while (offset < bytes.Length)
            {
                if (count == buffer.Length && !TryFlush()) return false;
                if (count == 0 && bytes.Length - offset >= buffer.Length)
                {
                    bool success = stream.TryWrite(bytes.Slice(offset));
                    if (!success) failed = true;
                    return success;
                }
                int amount = bytes.Length - offset;
                if (amount > buffer.Length - count) amount = buffer.Length - count;
                bytes.Slice(offset, amount).CopyTo(buffer.AsSpan(count, amount));
                count += amount;
                offset += amount;
            }
            return true;
        }

        public void Dispose()
        {
            // A reported write failure is terminal; retrying could duplicate a partial write.
            if (!failed) Flush();
        }

        // Bound by syntax identity to the existing fatal panic effect.
        private static void Check(bool invalid) { }
    }
}

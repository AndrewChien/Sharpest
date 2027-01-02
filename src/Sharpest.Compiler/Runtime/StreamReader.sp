using System;
using System.Collections.Generic;

namespace System.IO
{
    public class StreamReader : IDisposable
    {
        private FileStream stream;
        private byte[] buffer;
        private List<byte> pending;
        private int position;
        private int count;
        private bool started;
        private bool skipLf;
        private bool eof;
        private bool failed;

        public StreamReader(in string path)
            : this(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read)) { }

        private StreamReader(FileStream stream)
        {
            this.stream = stream;
            buffer = new byte[4096];
            pending = new List<byte>();
        }

        public static bool TryOpen(in string path, out StreamReader? reader)
        {
            reader = null;
            if (!FileStream.TryOpen(path, FileMode.Open, FileAccess.Read, FileShare.Read, out FileStream? opened)) return false;
            reader = new StreamReader((FileStream)opened);
            return true;
        }

        public string? ReadLine()
        {
            bool success = TryReadLine(out string? line);
            Check(!success);
            return line;
        }

        public bool TryReadLine(out string? line)
        {
            line = null;
            if (failed) return false;
            if (!started && !Start()) return false;
            pending.Clear();
            while (true)
            {
                if (!Available())
                {
                    if (failed) return false;
                    if (pending.Count == 0) return true;
                    byte[] remaining = pending.ToArray();
                    return Publish(remaining, out line);
                }
                if (skipLf)
                {
                    skipLf = false;
                    if (buffer[position] == 10)
                    {
                        position++;
                        continue;
                    }
                }
                int start = position;
                while (position < count && buffer[position] != 10 && buffer[position] != 13) position++;
                int length = position - start;
                if (position < count)
                {
                    skipLf = buffer[position] == 13;
                    position++;
                    if (pending.Count == 0)
                    {
                        byte[] bytes = buffer.AsSpan(start, length).ToArray();
                        return Publish(bytes, out line);
                    }
                    pending.AddRange(buffer.AsSpan(start, length));
                    return Publish(pending.ToArray(), out line);
                }
                pending.AddRange(buffer.AsSpan(start, length));
            }
        }

        public string ReadToEnd()
        {
            bool success = TryReadToEnd(out string contents);
            Check(!success);
            return contents;
        }

        public bool TryReadToEnd(out string contents)
        {
            contents = "";
            if (failed) return false;
            if (!started && !Start()) return false;
            pending = new List<byte>();
            List<byte> remaining = new List<byte>();
            while (Available())
            {
                if (skipLf)
                {
                    skipLf = false;
                    if (buffer[position] == 10) position++;
                }
                remaining.AddRange(buffer.AsSpan(position, count - position));
                position = count;
            }
            if (failed) return false;
            var decoded = string.FromUtf8(remaining.IntoArray());
            if (decoded.IsErr)
            {
                failed = true;
                return false;
            }
            contents = decoded.Unwrap();
            return true;
        }

        private bool Start()
        {
            started = true;
            while (count < 3)
            {
                if (!stream.TryRead(buffer.AsSpan(count), out int read))
                {
                    failed = true;
                    return false;
                }
                if (read == 0)
                {
                    eof = true;
                    break;
                }
                count += read;
            }
            if (count >= 3 && buffer[0] == 239 && buffer[1] == 187 && buffer[2] == 191) position = 3;
            return true;
        }

        private bool Available()
        {
            if (position < count) return true;
            if (eof) return false;
            if (!stream.TryRead(buffer, out int read))
            {
                failed = true;
                return false;
            }
            position = 0;
            count = read;
            if (read == 0) eof = true;
            return read != 0;
        }

        private bool Publish(byte[] bytes, out string? line)
        {
            line = null;
            var decoded = string.FromUtf8(bytes);
            if (decoded.IsErr)
            {
                failed = true;
                return false;
            }
            line = decoded.Unwrap();
            return true;
        }

        // The owned FileStream and buffers are released by ordinary field cleanup.
        public void Dispose() { }

        // Bound by syntax identity to the existing fatal panic effect.
        private static void Check(bool invalid) { }
    }
}

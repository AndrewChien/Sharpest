namespace System
{
    public static class Console
    {
        public static string? ReadLine() => null;

        public static Sharpest.IO.ConsoleWriter Out => new(false);
        public static Sharpest.IO.ConsoleWriter Error => new(true);

        // The compiler supplies the checked output effect for these Write declarations.
        public static void Write(in string value) { }
        public static void WriteLine(in string value)
        {
            Write(value);
            Write("\r\n");
        }
        public static void Write(bool value) { }
        public static void WriteLine(bool value)
        {
            Write(value);
            Write("\r\n");
        }
        public static void Write(char value) { }
        public static void WriteLine(char value)
        {
            Write(value);
            Write("\r\n");
        }
        public static void Write(int value) { }
        public static void WriteLine(int value)
        {
            Write(value);
            Write("\r\n");
        }
        public static void Write(uint value) { }
        public static void WriteLine(uint value)
        {
            Write(value);
            Write("\r\n");
        }
        public static void Write(long value) { }
        public static void WriteLine(long value)
        {
            Write(value);
            Write("\r\n");
        }
        public static void Write(ulong value) { }
        public static void WriteLine(ulong value)
        {
            Write(value);
            Write("\r\n");
        }
        public static void WriteLine() => Write("\r\n");
    }
}

namespace Sharpest.IO
{
    public readonly struct ConsoleWriter
    {
        private readonly bool isError;
        internal ConsoleWriter(bool isError) { this.isError = isError; }
        public void Write(in string value) { }
        public void WriteLine(in string value)
        {
            Write(value);
            Write("\r\n");
        }
        public void Write(bool value) { }
        public void WriteLine(bool value)
        {
            Write(value);
            Write("\r\n");
        }
        public void Write(char value) { }
        public void WriteLine(char value)
        {
            Write(value);
            Write("\r\n");
        }
        public void Write(int value) { }
        public void WriteLine(int value)
        {
            Write(value);
            Write("\r\n");
        }
        public void Write(uint value) { }
        public void WriteLine(uint value)
        {
            Write(value);
            Write("\r\n");
        }
        public void Write(long value) { }
        public void WriteLine(long value)
        {
            Write(value);
            Write("\r\n");
        }
        public void Write(ulong value) { }
        public void WriteLine(ulong value)
        {
            Write(value);
            Write("\r\n");
        }
        public void WriteLine() => Write("\r\n");
    }
}

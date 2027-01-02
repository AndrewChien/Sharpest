namespace System
{
    public static class Console
    {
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

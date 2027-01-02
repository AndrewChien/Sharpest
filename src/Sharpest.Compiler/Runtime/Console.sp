namespace System
{
    public static class Console
    {
        // The compiler supplies the checked output effect for this declaration only.
        public static void Write(in string value) { }
        public static void WriteLine(in string value)
        {
            Write(value);
            Write("\r\n");
        }
        public static void WriteLine() => Write("\r\n");
    }
}

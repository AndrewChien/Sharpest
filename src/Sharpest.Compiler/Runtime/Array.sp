namespace System
{
    public static class Array
    {
        public static T[] Empty<T>() => new T[0];

        public static void Reverse<T>(T[] array)
        {
            Span<T> view = array;
            view.Reverse();
        }

        public static void Reverse<T>(T[] array, int index, int length)
        {
            Span<T> view = array;
            view.Slice(index, length).Reverse();
        }
    }
}

namespace System
{
    public static class Array
    {
        public static T[] Empty<T>() => new T[0];

        public static void Sort<T>(T[] array)
        {
            Span<T> view = array;
            view.Sort();
        }

        public static void Sort<T>(T[] array, int index, int length)
        {
            Span<T> view = array;
            view.Slice(index, length).Sort();
        }

        public static void Sort<T>(T[] array, Comparison<T> comparison)
        {
            Span<T> view = array;
            view.Sort(comparison);
        }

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

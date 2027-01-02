namespace System
{
    public static class Array
    {
        public static T[] Empty<T>() => new T[0];

        public static void Clear<T>(T[] array)
        {
            Span<T> view = array;
            view.Clear();
        }

        public static void Clear<T>(T[] array, int index, int length)
        {
            Span<T> view = array;
            view.Slice(index, length).Clear();
        }

        public static void Fill<T>(T[] array, T value)
        {
            Span<T> view = array;
            view.Fill(value);
        }

        public static void Fill<T>(T[] array, T value, int startIndex, int count)
        {
            Span<T> view = array;
            view.Slice(startIndex, count).Fill(value);
        }

        public static int IndexOf<T>(T[] array, T value)
        {
            ReadOnlySpan<T> view = array;
            return view.IndexOf(value);
        }

        public static int IndexOf<T>(T[] array, T value, int startIndex)
        {
            ReadOnlySpan<T> view = array;
            int result = view.Slice(startIndex).IndexOf(value);
            return result < 0 ? -1 : result + startIndex;
        }

        public static int IndexOf<T>(T[] array, T value, int startIndex, int count)
        {
            ReadOnlySpan<T> view = array;
            int result = view.Slice(startIndex, count).IndexOf(value);
            return result < 0 ? -1 : result + startIndex;
        }

        public static int LastIndexOf<T>(T[] array, T value)
        {
            ReadOnlySpan<T> view = array;
            return view.LastIndexOf(value);
        }

        public static int LastIndexOf<T>(T[] array, T value, int startIndex)
        {
            ReadOnlySpan<T> view = array;
            if (array.Length == 0)
            {
                if (startIndex >= -1 && startIndex <= 0) return -1;
                return view.Slice(startIndex).LastIndexOf(value);
            }
            int end = startIndex + view.Slice(startIndex, 1).Length;
            return view.Slice(0, end).LastIndexOf(value);
        }

        public static int LastIndexOf<T>(T[] array, T value, int startIndex, int count)
        {
            ReadOnlySpan<T> view = array;
            if (array.Length == 0)
            {
                if (startIndex >= -1 && startIndex <= 0 && count == 0) return -1;
                return view.Slice(-1, count).LastIndexOf(value);
            }
            int end = startIndex + view.Slice(startIndex, 1).Length;
            int start = end - count;
            int result = view.Slice(start, count).LastIndexOf(value);
            return result < 0 ? -1 : result + start;
        }

        public static int BinarySearch<T>(T[] array, T value)
        {
            ReadOnlySpan<T> view = array;
            return view.BinarySearch(value);
        }

        public static int BinarySearch<T>(T[] array, int index, int length, T value)
        {
            ReadOnlySpan<T> view = array;
            int result = view.Slice(index, length).BinarySearch(value);
            return result >= 0 ? result + index : result - index;
        }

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

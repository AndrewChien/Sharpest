namespace System
{
    public static class Array
    {
        public static T[] Empty<T>() => new T[0];

        public static void Copy<T>(T[] sourceArray, T[] destinationArray, int length)
        {
            Copy(sourceArray, 0, destinationArray, 0, length);
        }

        public static void Copy<T>(T[] sourceArray, int sourceIndex, T[] destinationArray, int destinationIndex, int length)
        {
            ReadOnlySpan<T> source = sourceArray;
            Span<T> destination = destinationArray;
            source.Slice(sourceIndex, length).CopyTo(destination.Slice(destinationIndex, length));
        }

        public static void ForEach<T>(T[] array, Action<T> action)
        {
            for (int i = 0; i < array.Length; i++)
                action(array[i]);
        }

        public static T[] FindAll<T>(T[] array, Predicate<T> match)
        {
            System.Collections.Generic.List<T> result = new();
            for (int i = 0; i < array.Length; i++)
                if (match(array[i])) result.Add(array[i]);
            return result.IntoArray();
        }

        public static TOutput[] ConvertAll<TInput, TOutput>(TInput[] array, Converter<TInput, TOutput> converter)
        {
            System.Collections.Generic.List<TOutput> result = new(array.Length);
            for (int i = 0; i < array.Length; i++)
                result.Add(converter(array[i]));
            return result.IntoArray();
        }

        public static bool Exists<T>(T[] array, Predicate<T> match)
        {
            return FindIndex(array, match) >= 0;
        }

        public static bool TrueForAll<T>(T[] array, Predicate<T> match)
        {
            for (int i = 0; i < array.Length; i++)
                if (!match(array[i])) return false;
            return true;
        }

        public static T Find<T>(T[] array, Predicate<T> match)
        {
            for (int i = 0; i < array.Length; i++)
                if (match(array[i])) return array[i];
            return default;
        }

        public static T FindLast<T>(T[] array, Predicate<T> match)
        {
            for (int i = array.Length - 1; i >= 0; i--)
                if (match(array[i])) return array[i];
            return default;
        }

        public static int FindIndex<T>(T[] array, Predicate<T> match)
        {
            return FindIndex(array, 0, array.Length, match);
        }

        public static int FindIndex<T>(T[] array, int startIndex, Predicate<T> match)
        {
            ReadOnlySpan<T> view = array;
            return FindIndex(array, startIndex, view.Slice(startIndex).Length, match);
        }

        public static int FindIndex<T>(T[] array, int startIndex, int count, Predicate<T> match)
        {
            ReadOnlySpan<T> view = array;
            ReadOnlySpan<T> window = view.Slice(startIndex, count);
            for (int i = 0; i < window.Length; i++)
                if (match(window[i])) return startIndex + i;
            return -1;
        }

        public static int FindLastIndex<T>(T[] array, Predicate<T> match)
        {
            return FindLastIndex(array, array.Length - 1, array.Length, match);
        }

        public static int FindLastIndex<T>(T[] array, int startIndex, Predicate<T> match)
        {
            return FindLastIndex(array, startIndex, startIndex + 1, match);
        }

        public static int FindLastIndex<T>(T[] array, int startIndex, int count, Predicate<T> match)
        {
            ReadOnlySpan<T> view = array;
            if (array.Length == 0 && startIndex == -1 && count == 0) return -1;
            int end = startIndex + view.Slice(startIndex, 1).Length;
            int first = end - count;
            ReadOnlySpan<T> window = view.Slice(first, count);
            for (int i = window.Length - 1; i >= 0; i--)
                if (match(window[i])) return first + i;
            return -1;
        }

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

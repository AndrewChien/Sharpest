using System;

class Buffer<T>
{
    public T[] Values;
    public ref T this[int index] => ref Values[index];
}

static class Program
{
    static ref T At<T>(Span<T> values, int index) => ref values[index];
    static ref readonly T Peek<T>(ReadOnlySpan<T> values, int index) => ref values[index];

    static int Main()
    {
        Buffer<int> buffer = new() { Values = [1, 3, 5] };
        ref int middle = ref buffer[1];
        middle += 4;
        int result = middle;

        Span<int> scratch = stackalloc int[] { 11, 13 };
        At(scratch, 1) = result;
        ref readonly int saved = ref Peek<int>(scratch, 1);
        return result == 7 && saved == 7 && buffer.Values[0] == 1 ? 0 : 1;
    }
}

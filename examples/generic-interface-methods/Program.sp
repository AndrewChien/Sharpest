using System;
using Sharpest.CompilerServices;

interface IBufferAccess
{
    [ReadOnlyReceiver]
    [return: BorrowedFrom("values")]
    ref readonly T Element<T>(ReadOnlySpan<T> values, int index = 0);
}

readonly struct BufferAccess : IBufferAccess
{
    public ref readonly U Element<U>(ReadOnlySpan<U> input, int position = 1)
        => ref input[position];
}

static class Program
{
    static ref readonly V First<C, V>(in C access, ReadOnlySpan<V> values)
        where C : IBufferAccess
        => ref access.Element(values: values);

    static int Main()
    {
        BufferAccess access = new();
        int[] values = [7, 3];
        ref readonly int first = ref First<BufferAccess, int>(in access, values);
        return first == 7 ? 0 : 1;
    }
}

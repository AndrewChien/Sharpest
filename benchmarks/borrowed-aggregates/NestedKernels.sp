using System;
using System.Runtime.CompilerServices;

readonly ref struct Part
{
    public ReadOnlySpan<int> Values { get; }
    public int Bias { get; }
    public Part(ReadOnlySpan<int> values, int bias) { Values = values; Bias = bias; }
}

readonly ref struct Pair
{
    public Part Left { get; }
    public Part Right { get; }
    public int Tag { get; }
    public Pair(Part left, Part right, int tag) { Left = left; Right = right; Tag = tag; }
}

readonly ref struct Envelope
{
    public Pair Content { get; }
    public Envelope(Pair value) { Content = value; }
}

static class Kernels
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    static Part Pick(Envelope value, bool first) => first ? value.Content.Left : value.Content.Right;

    public static int Read(int key, int index)
    {
        ReadOnlySpan<int> a = [3, 5, 7, 9];
        ReadOnlySpan<int> b = [11, 13, 17, 19];
        Envelope envelope = new(new Pair(new Part(a, 1), new Part(b, 2), 3));
        Part selected = Pick(envelope, key == 0);
        if (index < 0 || index >= selected.Values.Length) return -1;
        return selected.Values[index] + selected.Bias + envelope.Content.Tag;
    }
}

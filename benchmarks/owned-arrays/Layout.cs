using System;
namespace Sharpest.OwnedArrays;
public static class Views
{
    public static int Main() => 0;
    static int Nodes(ReadOnlySpan<Leaf> values) => values.Length;
    static int Entries(Span<Entry> values) => values.Length;
}

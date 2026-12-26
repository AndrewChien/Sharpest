using System;
struct Layout
{
    public Selector Selector;
    public Buffer Buffer;
}
readonly ref struct ViewLayout
{
    public readonly ReadOnlySpan<char> View;
    public ViewLayout(ReadOnlySpan<char> view) { View = view; }
}
static class LayoutProbe
{
    static int Main() => 0;
}

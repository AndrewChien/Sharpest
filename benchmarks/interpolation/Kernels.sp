public static class InterpolationKernels
{
    public static int Render(int value, int character, int present, int index)
    {
        char c = (char)character;
        bool flag = present != 0;
        string text = $"<{value}|{c}|{flag}|A中😀\0>";
        return index < 0 ? text.ByteLength : text.AsBytes()[index];
    }

    public static int Empty()
    {
        string value = default;
        string text = $"{value}";
        return text.ByteLength;
    }

    public static int Literal(int index)
    {
        string text = $"A{{B}}中";
        return index < 0 ? text.ByteLength : text.AsBytes()[index];
    }
}

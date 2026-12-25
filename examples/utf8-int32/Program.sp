static class Program
{
    static int Main()
    {
        byte[] minimum={45,50,49,52,55,52,56,51,54,52,56};
        byte[] overflow={50,49,52,55,52,56,51,54,52,56};
        int value;
        if (!Sharpest.Text.Utf8Parser.TryParseInt32(minimum,out value) || value!= -2147483648) return 1;
        if (Sharpest.Text.Utf8Parser.TryParseInt32(overflow,out value) || value!=0) return 2;
        minimum[1]=48;
        if (!Sharpest.Text.Utf8Parser.TryParseInt32(minimum,out value) || value!= -147483648) return 3;
        return 0;
    }
}

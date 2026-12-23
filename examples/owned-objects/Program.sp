class Sample
{
    public int Value;
}

static class Program
{
    static Sample Advance(Sample value)
    {
        value.Value++;
        return value;
    }

    static int Main()
    {
        Sample first=new() { Value=40 };
        Sample second=Advance(first);
        second=Advance(second);
        return second.Value==42 ? 0 : 1;
    }
}

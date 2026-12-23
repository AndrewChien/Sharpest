class Sample
{
    public int Value;
}

static class Program
{
    static int Read(in Sample value) => value.Value;

    static Sample Replace(ref Sample value,int next)
    {
        Sample old=value;
        value=new() { Value=next };
        return old;
    }

    static int Take(Sample value) => value.Value;

    static int Main()
    {
        Sample current=new() { Value=40 };
        int next=Read(current)+2;
        Sample old=Replace(ref current,next);
        int observed=Read(in current);
        return Take(old)==40 && observed==42 && Take(current)==42 ? 0 : 1;
    }
}

using System;

class Scratch : IDisposable
{
    public int[] Data;
    public int Size;

    public Scratch(int size)
    {
        Data = new int[size];
        Size = size;
    }

    public void Dispose()
    {
        // The compiler releases Data after this hook. Do not consume it here.
        if (Data.Length != Size)
        {
            int zero = 0;
            _ = 1 / zero;
        }
        Size = 0;
    }
}

static class Program
{
    static void Release<T>(T resource) where T : IDisposable
    {
        resource.Dispose();
    }

    static int Main()
    {
        using Scratch first = new(2);
        first.Data[0] = 3;
        first.Data[1] = 4;

        using (Scratch nested = new(1))
        {
            nested.Data[0] = first.Data[0] + first.Data[1];
            if (nested.Data[0] != 7)
                return 1;
        }

        Scratch early = new(1);
        Release(early);

        Scratch? optional = new Scratch(0);
        optional?.Dispose();
        Scratch? empty = null;
        empty?.Dispose();

        return first.Data[0] + first.Data[1] == 7 ? 0 : 2;
    }
}

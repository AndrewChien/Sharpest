using Sharpest.CompilerServices;

[return: BorrowedFrom("item")]
delegate ref T Alias<T>(ref int item);

[return: BorrowedFrom("item")]
delegate ref readonly T Reader<T>(in int item);

static class Program
{
    static Alias<T> Keep<T>(Alias<T> read) => read;

    static T Read<T>(Reader<T> read) where T : unmanaged
    {
        int value = 7;
        return read(in value);
    }

    public static int Main()
    {
        var access = Keep((ref int item) => ref item);
        int value = 3;
        access(ref value) = 7;
        if (value != 7)
            return 1;

        if (Read((in int item) => { return ref item; }) != 7)
            return 2;

        return 0;
    }
}

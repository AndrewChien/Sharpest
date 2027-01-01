using Sharpest.CompilerServices;

[return: BorrowedFrom("item")]
delegate ref T Alias<T>(ref int item);

delegate T Value<T>(ref int item);

static class Program
{
    static Alias<T> Keep<T>(Alias<T> read) => read;
    static Value<T> Keep<T>(Value<T> read) => read;

    static T Read<T>(Alias<T> read) where T : unmanaged
    {
        int value = 7;
        return read(ref value);
    }

    static T Read<T>(Value<T> read) where T : unmanaged
    {
        int value = 7;
        return read(ref value);
    }

    public static int Main()
    {
        var access = Keep((ref int item) => ref item);
        int value = 3;
        access(ref value) = 7;
        if (value != 7)
            return 1;

        if (Read((ref int item) => { return item; }) != 7)
            return 2;

        if (Read((ref int item) =>
        {
            static int Zero() { return 0; }
            Zero();
            return ref item;
        }) != 7)
            return 3;

        return 0;
    }
}

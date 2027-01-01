namespace App;

static class Program
{
    static T Read<T>(T value)
    {
        Box<T> box = new() { Value = value.Keep() };
        return box.Value;
    }

    static int Main()
    {
        Box<int> box = new() { Value = 7 };
        return Read(box.Value) == 7 && box.Value.Keep() == 7 ? 0 : 1;
    }
}

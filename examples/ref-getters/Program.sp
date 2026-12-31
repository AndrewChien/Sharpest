using Sharpest.CompilerServices;

interface ICell<T>
{
    [BorrowedFrom("this")]
    ref T Current { get; }

    [ReadOnlyReceiver, BorrowedFrom("this")]
    ref readonly T this[int index] { get; }
}

class Cell<T> : ICell<T>
{
    public T First;
    public T Second;
    public ref T Current => ref First;

    [ReadOnlyReceiver]
    public ref readonly T this[int index] => ref (index == 0 ? ref First : ref Second);
}

static class Program
{
    static ref T Current<TCell, T>(ref TCell cell) where TCell : ICell<T> => ref cell.Current;
    static ref readonly T At<TCell, T>(in TCell cell, int index) where TCell : ICell<T> => ref cell[index];

    static int Main()
    {
        Cell<int> cell = new() { First = 3, Second = 11 };
        ref int current = ref cell.Current;
        current += 4;
        int first = current;

        Current<Cell<int>, int>(ref cell) = 9;
        ref readonly int second = ref At<Cell<int>, int>(in cell, 1);
        return first == 7 && second == 11 && cell[0] == 9 ? 0 : 1;
    }
}

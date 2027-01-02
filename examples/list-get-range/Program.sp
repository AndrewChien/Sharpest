using System.Collections.Generic;

static class Program
{
    static List<T> CopyWindow<T>(in List<T> values, int index, int count) where T : unmanaged =>
        values.GetRange(index, count);

    static int Main()
    {
        List<int> values = new(16) { 10, 20, 30, 40 };
        List<int> selected = values.GetRange(count: 2, index: 1);
        if (selected.Count != 2 || selected.Capacity != 2) return 1;
        selected[0] = 7;
        if (values[1] != 20) return 2;

        List<int> last = CopyWindow(in values, 3, 1);
        List<int> empty = values.GetRange(values.Count, 0);
        values.Clear();
        if (empty.Count != 0 || empty.Capacity != 0) return 3;
        return selected[0] == 7 && selected[1] == 30 && last[0] == 40 ? 0 : 4;
    }
}

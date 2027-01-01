using System.Collections.Generic;

static class Program
{
    static int Main()
    {
        List<int> pending = new(8) { 3, 7, 7, 11 };
        bool removed = pending.Remove(item: 7);
        bool missing = pending.Remove(99);

        List<short> codes = new(4) { short.MinValue, 3, short.MinValue };
        bool removedCode = codes.Remove(short.MinValue);

        return removed && !missing && pending.Count == 3 && pending.Capacity == 8 &&
            pending[0] == 3 && pending[1] == 7 && pending[2] == 11 &&
            removedCode && codes.Count == 2 && codes.Capacity == 4 &&
            codes[0] == 3 && codes[1] == short.MinValue ? 0 : 1;
    }
}

using System;

static class Program
{
    static int Main()
    {
        char[] stored = { 's', 'h', 'a', 'r', 'p' };
        char[] same = { 's', 'h', 'a', 'r', 'p' };
        char[] changed = { 's', 'h', 'a', 'r', 'p', 'e', 's', 't' };
        char[] empty = new char[0];
        var distance = Fastenshtein.ReusableLevenshtein.Create(stored);
        stored[0] = 'x'; // The reusable object owns a copy of the input.
        for (int i = 0; i < 10; i++)
        {
            if (distance.DistanceFrom(same) != 0) return 1;
            if (distance.DistanceFrom(changed) != 3) return 2;
            if (distance.DistanceFrom(empty) != 5) return 3;
        }
        return distance.StoredLength() == 5 ? 0 : 4;
    }
}

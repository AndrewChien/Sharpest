using System;

public static class ReusableApi
{
    // Validate every result while exercising reuse and row reset in one object.
    public static int Check(ReadOnlySpan<char> stored, ReadOnlySpan<char> query, int expected, int rounds)
    {
        var distance = Fastenshtein.ReusableLevenshtein.Create(stored);
        char[] empty = new char[0];
        if (distance.StoredLength() != stored.Length) return 1;
        for (int i = 0; i < rounds; i++)
        {
            if (distance.DistanceFrom(query) != expected) return 2;
            if (distance.DistanceFrom(stored) != 0) return 3;
            if (distance.DistanceFrom(empty) != stored.Length) return 4;
        }
        return 0;
    }
}

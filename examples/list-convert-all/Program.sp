using System;
using System.Collections.Generic;

class Leaf
{
    public int Value;
}

struct Owned
{
    public Leaf Item;
}

static class Program
{
    static List<U> Map<T,U>(in List<T> values, Converter<T,U> converter) where T : unmanaged
        => values.ConvertAll(converter);

    static int Main()
    {
        List<short> values = new(8) { 1, 7, 9 };
        Converter<short,Leaf> create = static input => new Leaf { Value = input };
        List<Leaf> mapped = Map(in values, create);
        values.Clear();

        List<int> ids = new() { 2, 4 };
        List<Owned> owned = ids.ConvertAll(converter: static id => new Owned { Item = new Leaf { Value = id } });
        ids.Clear();

        List<int> empty = new();
        List<Leaf> none = empty.ConvertAll<Leaf>(static input => new Leaf { Value = 1 / input });

        return mapped.Count == 3 && mapped.Capacity == 3 && mapped[0].Value == 1 &&
            mapped[1].Value == 7 && mapped[2].Value == 9 && values.Count == 0 && values.Capacity == 8 &&
            owned.Count == 2 && owned[0].Item.Value == 2 && owned[1].Item.Value == 4 && ids.Count == 0 &&
            none.Count == 0 && none.Capacity == 0 ? 0 : 1;
    }
}

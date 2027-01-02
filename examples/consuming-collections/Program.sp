using System;
using System.Collections.Generic;
using Sharpest.Collections;

class Item
{
    public int Value;
}

static class Program
{
    public static int Main()
    {
        Item[] input = [new Item { Value = 1 }, new Item { Value = 2 }];
        OwnedIterator<Item> source = input.IntoIter();
        List<Item> values = new(collection: source);
        values.AddRange(new Item[] { new Item { Value = 3 } }.IntoIter());
        values.InsertRange(1, new Item[] { new Item { Value = 7 } }.IntoIter());

        Item[] result = [..values.IntoIter()];
        Console.WriteLine(result.Length);
        foreach (var item in result) Console.WriteLine(item.Value);
        return 0;
    }
}

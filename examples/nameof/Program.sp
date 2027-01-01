using System;

sealed class Item
{
    public int Value;
}

static class Program
{
    const string ValueName = nameof(Item.Value);

    static string ParameterName(int value) => nameof(value);
    static string Label(string name = ValueName) => name;

    public static int Main()
    {
        int pending;
        const string PendingName = nameof(pending);
        if (PendingName != "pending" || Label() != "Value")
            return 1;

        Func<string> label = static () => nameof(pending);
        if (label() != PendingName)
            return 2;

        Item item = new() { Value = 7 };
        Item owner = item;
        if (nameof(item.Value) != ValueName || owner.Value != 7)
            return 3;

        return ParameterName(7) == "value" ? 0 : 4;
    }
}

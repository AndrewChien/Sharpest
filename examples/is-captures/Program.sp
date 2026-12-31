class Holder
{
    public int Value;

    public Holder(int value) => Value = value is >0 and var number ? number : 0;
}

static class Program
{
    static int PositiveOrZero(int value)
    {
        if (value is not (>0 and int number)) return 0;
        return number;
    }

    static int Select(int value)
    {
        int fallback = 0;
        ref int chosen = ref (value is >0 and var number ? ref number : ref fallback);
        return chosen;
    }

    static int Sum()
    {
        int total = 0;
        for (int i = 0; i is var current && current < 3; i = current + 1)
            total += current;
        return total;
    }

    static string Dynamic()
    {
        string text = "";
        text += "A";
        return text;
    }

    static int Score(in string text) => text == "A" ? 1 : 0;

    static int Above(int threshold)
    {
        if (Score(Dynamic()) is var number && number > threshold) return number;
        return 0;
    }

    static int Main()
    {
        Holder value = new(7);
        return value.Value == 7 && PositiveOrZero(7) == 7 && PositiveOrZero(0) == 0 &&
            Select(7) == 7 && Select(0) == 0 && Sum() == 3 &&
            Above(0) == 1 && Above(2) == 0 ? 0 : 1;
    }
}

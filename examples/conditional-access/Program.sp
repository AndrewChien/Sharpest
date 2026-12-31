using System;

class Node
{
    public int Value;
    public Node? Next;
    public void Add(int amount) { Value += amount; }
    public Node Create(int value) => new Node { Value = value };
}

struct Counter
{
    public int Value;
    public int Bump() { Value++; return Value; }
}

static class Program
{
    static int Mark(ref int count) { count++; return 7; }

    static int Main()
    {
        Node? missing = null;
        int count = 0;
        missing?.Add(Mark(ref count));
        if (count != 0) return 1;

        Node? head = new Node { Value = 3, Next = new Node { Value = 7 } };
        head?.Add(4);
        if ((head?.Value ?? 0) != 7 || (head?.Next?.Value ?? 0) != 7) return 2;

        Counter? snapshot = new Counter { Value = 3 };
        if ((snapshot?.Bump() ?? 0) != 4 || snapshot.Value.Value != 3) return 3;

        int[]? numbers = new int[] { 3, 4 };
        numbers?.AsSpan().Fill(7);
        if ((numbers?[^1] ?? 0) != 7) return 4;

        Node? created = head?.Create(7);
        return (created?.Value ?? 0) == 7 ? 0 : 5;
    }
}

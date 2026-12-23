namespace Sharpest.Benchmarks;

public struct Point
{
    public int X;
    public int Y;
}

public struct Particle
{
    public Point Position;
    public Point Velocity;
    public int Weight;
    public bool Active;
}

public static class Kernels
{
    public static int Integer(int rounds, int seed)
    {
        int value = (seed & 1023) + 1;
        int sum = 0;
        for (int i = 0; i < rounds; i++)
        {
            value = (value * 17 + i % 31) % 1009;
            sum = (sum + value) % 65521;
        }
        return sum;
    }

    private static Particle Advance(Particle value, int step)
    {
        value.Position.X = (value.Position.X + value.Velocity.X + (step & 7)) & 65535;
        value.Position.Y = (value.Position.Y + value.Velocity.Y - (step & 3)) & 65535;
        value.Weight = (value.Weight + 1) & 31;
        if ((step & 31) == 0) value.Active = !value.Active;
        return value;
    }

    public static int Struct(int rounds, int seed)
    {
        Particle first = new()
        {
            Position = new() { X = seed & 65535, Y = (seed >> 8) & 65535 },
            Velocity = new() { X = 3, Y = 5 },
            Weight = 7,
            Active = true
        };
        Particle second = first;
        second.Velocity.X = 11;
        int sum = 0;
        for (int i = 0; i < rounds; i++)
        {
            first = Advance(first, i);
            second = Advance(second, i + 1);
            if (first.Active) sum = (sum + first.Position.X * first.Weight) & 1073741823;
            if (second.Active) sum = (sum ^ second.Position.Y) & 1073741823;
        }
        return sum ^ first.Position.Y ^ second.Position.X;
    }
}

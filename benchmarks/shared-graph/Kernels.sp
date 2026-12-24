using System.Collections.Generic;
namespace Sharpest.SharedGraph;

public struct Node
{
    public int Left;
    public int Right;
    public int Value;
}

public static class Kernels
{
    public static int SharedGraph(int count, int seed)
    {
        if (count <= 0) return seed & 65535;
        List<Node> nodes = new(count);
        for (int i = 0; i < count; i++)
        {
            int left = (i * 17 + (seed & 65535)) % count;
            int right = (i * 31 + (seed & 65535)) % count;
            nodes.Add(new() { Left = left, Right = right, Value = (i * 13 + seed) & 65535 });
        }
        int checksum = seed & 65535;
        for (int i = 0; i < count; i++)
        {
            Node node = nodes[i];
            checksum = (checksum * 17 + node.Value + nodes[node.Left].Value * 3 + nodes[node.Right].Value * 5) & 65535;
        }
        return checksum;
    }
}

namespace Sharpest.TwoPhaseBorrows;

public struct Point { public int X; public int Y; }
public class Node { public int Value; public int Tag; }

public static class Kernels
{
    private static int ReadInt(in int value) => value;
    private static void SetInt(ref int value,int next) { value=next; }
    private static int ReadPoint(in Point value) => (value.X+value.Y)&65535;
    private static void SetPoint(ref Point value,int next) { value.X=(next*17)&65535; value.Y=(next+3)&65535; }
    private static int ReadNode(in Node value) => (value.Value+value.Tag)&65535;
    private static void SetNode(ref Node value,int next) { value.Value=(next*17)&65535; value.Tag=(next+3)&65535; }

    public static int Scalar(int rounds,int seed)
    {
        int value=seed&65535;
        for(int i=0;i<rounds;i++)
        {
            SetInt(ref value,(ReadInt(in value)*17+i)&65535);
        }
        return value;
    }

    public static int Copy(int rounds,int seed)
    {
        Point value=new() { X=seed&65535,Y=3 };
        for(int i=0;i<rounds;i++)
        {
            SetPoint(ref value,(ReadPoint(in value)+i)&65535);
        }
        return value.X^value.Y;
    }

    public static int Owned(int rounds,int seed)
    {
        Node value=new() { Value=seed&65535,Tag=3 };
        for(int i=0;i<rounds;i++)
        {
            SetNode(ref value,(ReadNode(in value)+i)&65535);
        }
        return value.Value^value.Tag;
    }
}

namespace Sharpest.OwnedObjects;

public struct Point
{
    public int X;
    public int Y;
}

public class Node
{
    public int Value;
    public bool Flag;
    public Point Point;
}

public class Leaf
{
    public int Value;
}

public class Pair
{
    public Leaf Left;
    public Leaf Right;
    public int Tag;
}

public struct InlinePair
{
    public Leaf Left;
    public Leaf Right;
    public int Tag;
}

public static class Kernels
{
    public static int TransferOwned(int rounds,int seed)
    {
        int checksum=seed&65535;
        for(int i=0;i<rounds;i++)
        {
            InlinePair current=new()
            {
                Left=new() { Value=(checksum+i)&65535 },
                Right=new() { Value=(checksum*3+i)&65535 },
                Tag=i&7
            };
            int before=VisitSplit(current.Left,current.Right,5,i,current.Tag);
            Leaf retained=current.Left=current.Right;
            checksum=(checksum+before+VisitSplit(retained,retained,5,i,current.Tag))&65535;
        }
        return checksum;
    }

    private static int VisitSplit(in Leaf left,in Leaf right,int depth,int salt,int tag)
    {
        if(depth==0) return (left.Value+3*right.Value+salt+tag)&65535;
        int first=VisitSplit(left,right,depth-1,salt+1,tag);
        int second=VisitSplit(left,right,depth-1,salt+3,tag);
        return (first*17+second+tag)&65535;
    }

    public static int PartialOwned(int rounds,int seed)
    {
        int checksum=seed&65535;
        for(int i=0;i<rounds;i++)
        {
            InlinePair current=new()
            {
                Left=new() { Value=(checksum+i)&65535 },
                Right=new() { Value=(checksum*3+i)&65535 },
                Tag=i&7
            };
            Leaf left=current.Left;
            checksum=(checksum+VisitSplit(left,current.Right,5,i,current.Tag))&65535;
        }
        return checksum;
    }

    private static int VisitInline(in InlinePair value,int depth,int salt)
    {
        if(depth==0) return (value.Left.Value+3*value.Right.Value+salt+value.Tag)&65535;
        int first=VisitInline(value,depth-1,salt+1);
        int second=VisitInline(value,depth-1,salt+3);
        return (first*17+second+value.Tag)&65535;
    }

    public static int InlineOwned(int rounds,int seed)
    {
        int checksum=seed&65535;
        for(int i=0;i<rounds;i++)
        {
            InlinePair current=new()
            {
                Left=new() { Value=(checksum+i)&65535 },
                Right=new() { Value=(checksum*3+i)&65535 },
                Tag=i&7
            };
            current.Left=new() { Value=(current.Left.Value*17+current.Right.Value+5)&65535 };
            checksum=(checksum+VisitInline(current,5,i))&65535;
        }
        return checksum;
    }

    private static int VisitPair(in Pair value,int depth,int salt)
    {
        if(depth==0) return (value.Left.Value+3*value.Right.Value+salt+value.Tag)&65535;
        int first=VisitPair(value,depth-1,salt+1);
        int second=VisitPair(value,depth-1,salt+3);
        return (first*17+second+value.Tag)&65535;
    }

    public static int Nested(int rounds,int seed)
    {
        int checksum=seed&65535;
        for(int i=0;i<rounds;i++)
        {
            Pair current=new()
            {
                Left=new() { Value=(checksum+i)&65535 },
                Right=new() { Value=(checksum*3+i)&65535 },
                Tag=i&7
            };
            current.Left=new() { Value=(current.Left.Value*17+current.Right.Value+5)&65535 };
            checksum=(checksum+VisitPair(current,5,i))&65535;
        }
        return checksum;
    }

    private static void AdvanceBorrowed(ref Node value,int step)
    {
        value.Value=(value.Value*17+value.Point.Y+step)&65535;
        value.Point.X+=value.Flag ? 2 : 1;
    }

    private static int Visit(in Node value,int depth,int salt)
    {
        if(depth==0) return (value.Value+salt)&65535;
        int first=Visit(value,depth-1,salt+1);
        int second=Visit(value,depth-1,salt+3);
        return (first*17+second+value.Point.X)&65535;
    }

    public static int Borrowed(int rounds,int seed)
    {
        int checksum=seed&65535;
        for(int i=0;i<rounds;i++)
        {
            Node current=new()
            {
                Value=(checksum+i)&65535,
                Flag=(i&1)==0,
                Point=new() { X=3,Y=5 }
            };
            AdvanceBorrowed(ref current,i);
            checksum=((checksum+Visit(current,5,i))^current.Point.X)&65535;
        }
        return checksum;
    }

    private static Node Advance(Node value, int step)
    {
        value.Value = (value.Value * 17 + value.Point.Y + step) & 65535;
        value.Point.X += value.Flag ? 2 : 1;
        return value;
    }

    public static int Owned(int rounds, int seed)
    {
        int checksum = seed & 65535;
        for (int i = 0; i < rounds; i++)
        {
            Node current = new()
            {
                Value = (checksum + i) & 65535,
                Flag = (i & 1) == 0,
                Point = new() { X = 3, Y = 5 }
            };
            Node moved = Advance(current, i);
            checksum = ((checksum ^ moved.Value) + moved.Point.X) & 65535;
        }
        return checksum;
    }
}

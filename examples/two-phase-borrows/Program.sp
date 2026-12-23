class Node { public int Value; }
struct Pair { public int Left; public int Right; }

static class Program
{
    static int Read(in Node value) => value.Value;
    static void Replace(ref Node value,int next) { value=new() { Value=next }; }
    static void Set(ref int target,int next) { target=next; }

    public static int Main()
    {
        Node value=new() { Value=2 };
        Replace(ref value,Read(in value)+1);
        Pair pair=new() { Left=4,Right=5 };
        Set(ref pair.Left,pair.Left+pair.Right);
        for(int i=0;i<3;i++) Replace(ref value,value.Value+1);
        return value.Value==6 && pair.Left==9 && pair.Right==5 ? 0 : 1;
    }
}

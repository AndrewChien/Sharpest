namespace Sharpest.BorrowRestoration;

class Node { public int Value; }

public static class Kernels
{
    static ref Node Choose(ref Node a,ref Node b,bool choose) => ref(choose?ref a:ref b);

    public static int Restore(int count,int seed)
    {
        Node a=new() { Value=seed&65535 };
        Node b=new() { Value=3 };
        for(int i=0;i<count;i++)
        {
            ref Node selected=ref Choose(ref a,ref b,(i&1)==0);
            Node old=selected;
            selected=new() { Value=(old.Value*17+i)&65535 };
        }
        return a.Value^b.Value;
    }
}

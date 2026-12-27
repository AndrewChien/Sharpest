using System.Runtime.CompilerServices;

public class Leaf { public int Value; }

public static class Api
{
    static bool Pick(int a,int b,int flag,out int value) { value=flag!=0?a:b;return flag!=0; }
    static void Two(int a,int b,out int x,out int y) { x=a;y=b; }
    [MethodImpl(MethodImplOptions.NoInlining)]
    static void Make(int value,out Leaf leaf) { leaf=new Leaf{Value=value}; }

    public static int Inferred(int a,int b,int flag) { Pick(a,b,flag,out var value);return value; }
    public static int InferredControl(int a,int b,int flag) { int value;Pick(a,b,flag,out value);return value; }
    public static int Typed(int a,int b,int flag) { Two(a,b,out int x,out int y);return (x*31)^y; }
    public static int TypedControl(int a,int b,int flag) { int x,y;Two(a,b,out x,out y);return (x*31)^y; }
    public static int Discard(int a,int b,int flag) { Two(a,b,out var x,out _);return x; }
    public static int DiscardControl(int a,int b,int flag) { int x,y;Two(a,b,out x,out y);return x; }
    public static int Owned(int a,int b,int flag) { Make(flag!=0?a:b,out var value);return value.Value; }
    public static int OwnedControl(int a,int b,int flag) { Leaf value;Make(flag!=0?a:b,out value);return value.Value; }
    public static int OwnedDiscard(int a,int b,int flag) { Make(a,out _);return b; }
    public static int OwnedDiscardControl(int a,int b,int flag) { { Leaf value;Make(a,out value); }return b; }
}

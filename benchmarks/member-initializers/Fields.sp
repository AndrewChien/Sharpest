class Triple {
    public int First;public int Second;public int Third;
    public Triple(int first,int third){First=3;Second=7;Third=11;First=first;Third=third;}
    public int Code()=>First*31+Second*7+Third;
}
class Leaf {public int Value;public Leaf(int value){Value=value;}}
class Entry {
    public Leaf Item;public int Tag;
    public Entry(Leaf item,int tag){Item=new Leaf(1);Tag=5;Item=item;Tag=tag;}
}
class Box<T> where T:unmanaged {public T Value;public Box(T value){Value=default;Value=value;}}
class Counter {public int Value;public Counter(){Value=21;}}
public static class Api {
    public static int Main()=>0;
    static int Mark(ref int trace,int n){trace=trace*17+n;return n;}
    public static int Scalar(int a,int b,int c){
        int trace=0;Triple value=new(third:Mark(ref trace,a),first:Mark(ref trace,b)){Second=7+c};
        return value.Code()^trace^c;
    }
    public static int Owned(int a,int b,int c){
        Entry value=new(tag:b,item:new Leaf(a)){Item=new Leaf(c)};
        return value.Item.Value*31+value.Tag;
    }
    public static int Generic(int a,int b,int c){Box<int> value=new(a);return value.Value*b+c;}
    public static int Defaults(int a,int b,int c){Counter zero=new();Counter value=new(){Value=b*3};return (zero.Value+value.Value)^(a+c);}
}

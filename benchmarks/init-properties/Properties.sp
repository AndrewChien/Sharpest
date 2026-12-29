class Triple {
    public int First{get;init;}public int Second{get;init;}public int Third{get;init;}
    public Triple(int first,int second=7,int third=3){First=first;Second=second;Third=third;}
    public int Code()=>First*31+Second*7+Third;
}
class Leaf {public int Value{get;init;}public Leaf(int value){Value=value;}}
class Entry {
    public Leaf Item{get;init;}public int Tag{get;init;}
    public Entry(Leaf item,int tag){Item=item;Tag=tag;}
}
class Box<T> {public T Value{get;init;}public Box(T value){Value=value;}}
class Counter {public int Value{get;init;}public Counter(int n=7,int scale=3){Value=n*scale;}}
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
    public static int Defaults(int a,int b,int c){Counter zero=new();Counter value=new(n:b);return (zero.Value+value.Value)^(a+c);}
}

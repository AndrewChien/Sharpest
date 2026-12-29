class Triple {
    public int First;public int Second;public int Third;
    public int Code()=>First*31+Second*7+Third;
}
class Leaf {public int Value;}
class Entry {public Leaf Item;public int Tag;}
class Box<T> {public T Value;}
class Counter {public int Value;}
public static class Api {
    public static int Main()=>0;
    static int Mark(ref int trace,int n){trace=trace*17+n;return n;}
    public static int Scalar(int a,int b,int c){
        int trace=0;int third=Mark(ref trace,a);int first=Mark(ref trace,b);
        Triple value=new(){First=first,Second=7,Third=third};
        return value.Code()^trace^c;
    }
    public static int Owned(int a,int b,int c){
        Leaf input=new(){Value=a};Entry value=new(){Item=input,Tag=b};value.Item=new(){Value=c};
        return value.Item.Value*31+value.Tag;
    }
    public static int Generic(int a,int b,int c){Box<int> value=new(){Value=a};return value.Value*b+c;}
    public static int Defaults(int a,int b,int c){Counter zero=new(){Value=21};Counter value=new(){Value=b*3};return (zero.Value+value.Value)^(a+c);}
}

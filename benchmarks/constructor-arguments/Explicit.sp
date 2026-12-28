using System;

public struct Triple {
    public int First;public int Second;public int Third;
    public Triple(int first,int second=7,int third=3){First=first;Second=second;Third=third;}
    public readonly int Code=>First*31+Second*7+Third;
}
public struct Box<T> where T:unmanaged {
    public T Value;
    public Box(T value,T fallback=default(T),bool take=true){Value=take?value:fallback;}
}
public readonly ref struct Window {
    readonly ReadOnlySpan<int> data;
    public int Offset{get;}public int Tag{get;}
    public Window(ReadOnlySpan<int> data,int offset=1,int tag=7){this.data=data;Offset=offset;Tag=tag;}
    public int Read()=>data[Offset]^Tag;
}
public struct Counter {
    public int Value;
    public Counter(int n=7,int scale=3){Value=n*scale;}
}
public static class Api {
    static int Mark(ref int trace,int n){trace=trace*17+n;return n;}
    public static int Order(int a,int b,int c){
        int trace=0;int third=Mark(ref trace,a);int first=Mark(ref trace,b);Triple value=new(first,7,third);
        return value.Code^trace^c;
    }
    public static int Generic(int a,int b,int c){Box<int> value=new(a,0,c!=0);return value.Value^b;}
    public static int View(int a,int b,int c){
        ReadOnlySpan<int> data=stackalloc int[]{a,b,c};Window value=new(data,1,7);
        return value.Read()^c;
    }
    public static int Defaults(int a,int b,int c){Counter zero=new();Counter value=new(b,3);return (zero.Value+value.Value)^(a+c);}
}

using System;

readonly struct Position {
    public int Offset{get;}
    public int Row{get;}
    public Position(int offset,int row=7){Offset=offset;Row=row;}
}

readonly ref struct Reader {
    readonly ReadOnlySpan<int> data;
    public int Tag{get;}
    public Reader(ReadOnlySpan<int> source,int tag=7){data=source;Tag=tag;}
    public int Read()=>data[0]+Tag;
}

struct Choice<T> where T:unmanaged {
    public T Value;
    public Choice(T value,T fallback=default(T),bool take=true){Value=take?value:fallback;}
}

static class Program {
    static int Mark(ref int trace,int n){trace=trace*10+n;return n;}
    static int Main(){
        int trace=0;
        Position position=new(row:Mark(ref trace,1),offset:Mark(ref trace,2));
        int[] values={7};
        Reader reader=new(source:values);
        Choice<int> choice=new(take:false,value:9);
        Position zero=new();
        return trace==12&&position.Offset==2&&position.Row==1&&reader.Read()==14&&choice.Value==0&&zero.Row==0?0:1;
    }
}

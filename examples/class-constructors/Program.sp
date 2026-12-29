class Leaf {
    public int Value;
    public Leaf(int value=7){Value=value;}
}
class Entry<T> {
    private readonly T item;
    public int Tag;
    public Entry(T value,int tag=3){item=value;Tag=tag;}
    public int ReadTag()=>Tag;
}
class Owner {
    public Leaf Item;
    public Owner(int value){Item=new(value);}
    public int Read()=>Item.Value;
}
static class Program {
    public static int Main(){
        Entry<int> entry=new(tag:3,value:7);
        Owner owner=new(1){Item=new()};
        return entry.ReadTag()==3&&owner.Read()==7?0:1;
    }
}

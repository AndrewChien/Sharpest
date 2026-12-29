readonly struct Settings {
    public int Scale {get;init;}
}
class Leaf {
    public int Value {get;init;}
    public Leaf(int value){Value=value;}
}
class WorkItem<T> {
    public T Data {get;init;}
    public Settings Settings {get;init;}
    public WorkItem(T data){Data=data;}
}
static class Program {
    static int Main(){
        WorkItem<Leaf> item=new(new Leaf(1)){
            Data=new Leaf(7),
            Settings=new(){Scale=3}
        };
        return item.Data.Value*item.Settings.Scale==21?0:1;
    }
}

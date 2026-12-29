class Leaf { public int Value{get;init;}=7; }
class Options {
    public int Scale{get;init;}=3;
    public bool Enabled{get;init;}=true;
    public Leaf Item{get;}=new();
    public int[] Buffer=new int[4];
}
readonly struct Counter {
    public int Value{get;init;}=7;
    public Counter(){}
}
static class Program {
    static int Main(){
        Options options=new(){Scale=5};
        Counter constructed=new();
        Counter zero=default;
        return options.Enabled&&options.Scale==5&&options.Item.Value==7&&options.Buffer.Length==4&&constructed.Value==7&&zero.Value==0?0:1;
    }
}

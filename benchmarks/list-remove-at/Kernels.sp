using System.Collections.Generic;

class Leaf { public int Value; }
public static class Api {
    static int Width(int n)=>n<0?0:n>256?256:n;
    static int Steps(int n,int width)=>n<0?0:n>width?width:n;
    static int Value(int i,int seed)=>(i*17+seed)&65535;
    public static int Scalar(int width,int removals,int seed){
        width=Width(width);removals=Steps(removals,width);int checksum=seed;
        List<int> values=new(width);
        for(int i=0;i<width;i++)values.Add(Value(i,seed));
        for(int step=0;step<removals;step++){
            int index=((seed+step*13)&65535)%values.Count;
            checksum=checksum*31+values[index];
            values.RemoveAt(index:index);
            checksum=checksum*31+values.Count;
        }
        foreach(int value in values)checksum=checksum*31+value;
        return checksum;
    }
    public static int Owned(int width,int removals,int seed){
        width=Width(width);removals=Steps(removals,width);int checksum=seed;
        List<Leaf> values=new(width);
        for(int i=0;i<width;i++)values.Add(new(){Value=Value(i,seed)});
        for(int step=0;step<removals;step++){
            int index=((seed+step*13)&65535)%values.Count;
            checksum=checksum*31+values[index].Value;
            values.RemoveAt(index);
            checksum=checksum*31+values.Count;
        }
        foreach(var value in values)checksum=checksum*31+value.Value;
        return checksum;
    }
}

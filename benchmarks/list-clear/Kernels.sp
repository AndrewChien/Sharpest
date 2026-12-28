using System.Collections.Generic;

class Leaf { public int Value; }
public static class Api {
    static int Width(int n)=>n<0?0:n>256?256:n;
    static int Rounds(int n)=>n<0?0:n>16?16:n;
    static int Value(int batch,int i,int seed)=>(batch*13+i*17+seed)&65535;
    public static int ScalarReuse(int width,int rounds,int seed){
        width=Width(width);rounds=Rounds(rounds);int checksum=seed;
        List<int> values=new(width);
        for(int r=0;r<rounds;r++){
            for(int i=0;i<width;i++)values.Add(Value(r,i,seed));
            foreach(int value in values)checksum=checksum*31+value;
            values.Clear();
        }
        return checksum;
    }
    public static int ScalarRebuild(int width,int rounds,int seed){
        width=Width(width);rounds=Rounds(rounds);int checksum=seed;
        for(int r=0;r<rounds;r++){
            List<int> values=new(width);
            for(int i=0;i<width;i++)values.Add(Value(r,i,seed));
            foreach(int value in values)checksum=checksum*31+value;
        }
        return checksum;
    }
    public static int OwnedReuse(int width,int rounds,int seed){
        width=Width(width);rounds=Rounds(rounds);int checksum=seed;
        List<Leaf> values=new(width);
        for(int r=0;r<rounds;r++){
            for(int i=0;i<width;i++)values.Add(new(){Value=Value(r,i,seed)});
            foreach(var value in values)checksum=checksum*31+value.Value;
            values.Clear();
        }
        return checksum;
    }
    public static int OwnedRebuild(int width,int rounds,int seed){
        width=Width(width);rounds=Rounds(rounds);int checksum=seed;
        for(int r=0;r<rounds;r++){
            List<Leaf> values=new(width);
            for(int i=0;i<width;i++)values.Add(new(){Value=Value(r,i,seed)});
            foreach(var value in values)checksum=checksum*31+value.Value;
        }
        return checksum;
    }
}

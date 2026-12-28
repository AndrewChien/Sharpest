using System.Collections.Generic;
using System.Runtime.CompilerServices;

class Leaf { public int Value; }
public static class Api {
    static int Width(int n)=>n<0?0:n>256?256:n;
    static int Rounds(int n)=>n<0?0:n>16?16:n;
    static int Value(int batch,int i,int seed)=>(batch*13+i*17+seed)&65535;
    [MethodImpl(MethodImplOptions.NoInlining)]
    static Leaf Make(int value)=>new(){Value=value};
    public static int Scalar(int width,int rounds,int seed){
        width=Width(width);rounds=Rounds(rounds);int checksum=seed;
        for(int r=0;r<rounds;r++){
            List<int> values=new(width);
            for(int i=0;i<width;i++)values.Add(Value(r,i,seed));
            foreach(var value in values)checksum=checksum*31+value;
        }
        return checksum;
    }
    public static int ScalarControl(int width,int rounds,int seed){
        width=Width(width);rounds=Rounds(rounds);int checksum=seed;
        for(int r=0;r<rounds;r++){
            List<int> values=new(width);
            for(int i=0;i<width;i++){int value=Value(r,i,seed);values.Add(value);}
            foreach(var value in values)checksum=checksum*31+value;
        }
        return checksum;
    }
    public static int Owned(int width,int rounds,int seed){
        width=Width(width);rounds=Rounds(rounds);int checksum=seed;
        for(int r=0;r<rounds;r++){
            List<Leaf> values=new(width);
            for(int i=0;i<width;i++)values.Add(Make(Value(r,i,seed)));
            foreach(var value in values)checksum=checksum*31+value.Value;
        }
        return checksum;
    }
    public static int OwnedControl(int width,int rounds,int seed){
        width=Width(width);rounds=Rounds(rounds);int checksum=seed;
        for(int r=0;r<rounds;r++){
            List<Leaf> values=new(width);
            for(int i=0;i<width;i++){Leaf value=Make(Value(r,i,seed));values.Add(value);}
            foreach(var value in values)checksum=checksum*31+value.Value;
        }
        return checksum;
    }
}

using System.Collections.Generic;

public static class Api {
    static int Size(int n)=>n<0?0:n>4096?4096:n;
    static int Value(int i,int seed)=>(i*17+seed)&65535;
    static int Run(int prefix,int suffix,int seed,bool reserve){
        prefix=Size(prefix);suffix=Size(suffix);
        List<int> values=new(1);
        for(int i=0;i<prefix;i++)values.Add(Value(i,seed));
        if(reserve)values.EnsureCapacity(values.Count+suffix);
        for(int i=0;i<suffix;i++)values.Add(Value(prefix+i,seed));
        int checksum=seed;
        foreach(int value in values)checksum=checksum*31+value;
        return checksum;
    }
    public static int Reserve(int prefix,int suffix,int seed)=>Run(prefix,suffix,seed,true);
    public static int Grow(int prefix,int suffix,int seed)=>Run(prefix,suffix,seed,false);
}

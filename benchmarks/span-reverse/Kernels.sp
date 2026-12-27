using System;
using System.Runtime.CompilerServices;
public struct Pair {public byte Tag;public bool Flag;public int X;}
public static class Api {
public static int Int(int length,int seed)=>WorkInt(length,seed,false);
public static int IntLoop(int length,int seed)=>WorkInt(length,seed,true);
static int WorkInt(int length,int seed,bool manual){
    int[] values=new int[length+2];
    for(int i=0;i<values.Length;i++)values[i]=(int)(seed+i*31);
    Span<int> view=values.AsSpan(1,length);
    if(manual){for(int i=0;i<view.Length/2;i++){int j=view.Length-1-i;int saved=view[i];view[i]=view[j];view[j]=saved;}}else{view.Reverse();}
    return FoldInt(values,length);
}
[MethodImpl(MethodImplOptions.NoInlining)]
static int FoldInt(ReadOnlySpan<int> values,int result){
    for(int i=0;i<values.Length;i++){result=(result*31)^values[i];}return result;
}
public static int Byte(int length,int seed)=>WorkByte(length,seed,false);
public static int ByteLoop(int length,int seed)=>WorkByte(length,seed,true);
static int WorkByte(int length,int seed,bool manual){
    byte[] values=new byte[length+2];
    for(int i=0;i<values.Length;i++)values[i]=(byte)(seed+i*31);
    Span<byte> view=values.AsSpan(1,length);
    if(manual){for(int i=0;i<view.Length/2;i++){int j=view.Length-1-i;byte saved=view[i];view[i]=view[j];view[j]=saved;}}else{view.Reverse();}
    return FoldByte(values,length);
}
[MethodImpl(MethodImplOptions.NoInlining)]
static int FoldByte(ReadOnlySpan<byte> values,int result){
    for(int i=0;i<values.Length;i++){result=(result*31)^values[i];}return result;
}
public static int Char(int length,int seed)=>WorkChar(length,seed,false);
public static int CharLoop(int length,int seed)=>WorkChar(length,seed,true);
static int WorkChar(int length,int seed,bool manual){
    char[] values=new char[length+2];
    for(int i=0;i<values.Length;i++)values[i]=(char)(seed+i*31);
    Span<char> view=values.AsSpan(1,length);
    if(manual){for(int i=0;i<view.Length/2;i++){int j=view.Length-1-i;char saved=view[i];view[i]=view[j];view[j]=saved;}}else{view.Reverse();}
    return FoldChar(values,length);
}
[MethodImpl(MethodImplOptions.NoInlining)]
static int FoldChar(ReadOnlySpan<char> values,int result){
    for(int i=0;i<values.Length;i++){result=(result*31)^values[i];}return result;
}
public static int Bool(int length,int seed)=>WorkBool(length,seed,false);
public static int BoolLoop(int length,int seed)=>WorkBool(length,seed,true);
static int WorkBool(int length,int seed,bool manual){
    bool[] values=new bool[length+2];
    for(int i=0;i<values.Length;i++)values[i]=((seed+i)&1)!=0;
    Span<bool> view=values.AsSpan(1,length);
    if(manual){for(int i=0;i<view.Length/2;i++){int j=view.Length-1-i;bool saved=view[i];view[i]=view[j];view[j]=saved;}}else{view.Reverse();}
    return FoldBool(values,length);
}
[MethodImpl(MethodImplOptions.NoInlining)]
static int FoldBool(ReadOnlySpan<bool> values,int result){
    for(int i=0;i<values.Length;i++){result=(result*31)^(values[i]?1:0);}return result;
}
public static int Pair(int length,int seed)=>WorkPair(length,seed,false);
public static int PairLoop(int length,int seed)=>WorkPair(length,seed,true);
static int WorkPair(int length,int seed,bool manual){
    Pair[] values=new Pair[length+2];
    for(int i=0;i<values.Length;i++)values[i]=new Pair{Tag=(byte)(seed+i*31),Flag=((seed+i)&1)!=0,X=seed+i*17};
    Span<Pair> view=values.AsSpan(1,length);
    if(manual){for(int i=0;i<view.Length/2;i++){int j=view.Length-1-i;Pair saved=view[i];view[i]=view[j];view[j]=saved;}}else{view.Reverse();}
    return FoldPair(values,length);
}
[MethodImpl(MethodImplOptions.NoInlining)]
static int FoldPair(ReadOnlySpan<Pair> values,int result){
    for(int i=0;i<values.Length;i++){result=(result*31)^values[i].Tag;result=(result*31)^(values[i].Flag?1:0);result=(result*31)^values[i].X;}return result;
}
public static int Nullable(int length,int seed)=>WorkNullable(length,seed,false);
public static int NullableLoop(int length,int seed)=>WorkNullable(length,seed,true);
static int WorkNullable(int length,int seed,bool manual){
    bool?[] values=new bool?[length+2];
    for(int i=0;i<values.Length;i++)values[i]=((seed+i)&3)==0?null:((seed+i)&3)==1;
    Span<bool?> view=values.AsSpan(1,length);
    if(manual){for(int i=0;i<view.Length/2;i++){int j=view.Length-1-i;bool? saved=view[i];view[i]=view[j];view[j]=saved;}}else{view.Reverse();}
    return FoldNullable(values,length);
}
[MethodImpl(MethodImplOptions.NoInlining)]
static int FoldNullable(ReadOnlySpan<bool?> values,int result){
    for(int i=0;i<values.Length;i++){result=(result*31)^(values[i].HasValue?(values[i].Value?1:0):-1);}return result;
}
}

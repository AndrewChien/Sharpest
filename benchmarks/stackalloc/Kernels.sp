using System;
using System.Runtime.CompilerServices;
public struct Pair {public byte Tag;public bool Flag;public int X;}
public static class Api {
public static int Int(int length,int seed){
    if(length<0||length>257)return -193;
    Span<int> values=stackalloc int[259];
    for(int i=0;i<values.Length;i++)values[i]=(int)(seed+i*31);
    values.Slice(1,length).Fill((int)(seed*13+7));
    return FoldInt(values,length);
}
[MethodImpl(MethodImplOptions.NoInlining)]
static int FoldInt(ReadOnlySpan<int> values,int result){
    for(int i=0;i<values.Length;i++){result=(result*31)^values[i];}return result;
}
public static int Byte(int length,int seed){
    if(length<0||length>257)return -193;
    Span<byte> values=stackalloc byte[259];
    for(int i=0;i<values.Length;i++)values[i]=(byte)(seed+i*31);
    values.Slice(1,length).Fill((byte)(seed*13+7));
    return FoldByte(values,length);
}
[MethodImpl(MethodImplOptions.NoInlining)]
static int FoldByte(ReadOnlySpan<byte> values,int result){
    for(int i=0;i<values.Length;i++){result=(result*31)^values[i];}return result;
}
public static int Char(int length,int seed){
    if(length<0||length>257)return -193;
    Span<char> values=stackalloc char[259];
    for(int i=0;i<values.Length;i++)values[i]=(char)(seed+i*31);
    values.Slice(1,length).Fill((char)(seed*13+7));
    return FoldChar(values,length);
}
[MethodImpl(MethodImplOptions.NoInlining)]
static int FoldChar(ReadOnlySpan<char> values,int result){
    for(int i=0;i<values.Length;i++){result=(result*31)^values[i];}return result;
}
public static int Pair(int length,int seed){
    if(length<0||length>257)return -193;
    Span<Pair> values=stackalloc Pair[259];
    for(int i=0;i<values.Length;i++)values[i]=new Pair(){Tag=(byte)(seed+i*31),Flag=((seed+i)&1)!=0,X=seed+i*17};
    values.Slice(1,length).Fill(new Pair(){Tag=(byte)(seed*13+7),Flag=(seed&1)!=0,X=seed^1515870810});
    return FoldPair(values,length);
}
[MethodImpl(MethodImplOptions.NoInlining)]
static int FoldPair(ReadOnlySpan<Pair> values,int result){
    for(int i=0;i<values.Length;i++){result=(result*31)^values[i].Tag;result=(result*31)^(values[i].Flag?1:0);result=(result*31)^values[i].X;}return result;
}
public static int Large(int length,int seed){
    if(length<0||length>257)return -193;
    Span<int> values=stackalloc int[32769];
    for(int i=0;i<values.Length;i++)values[i]=(int)(seed+i*31);
    values.Slice(1,length).Fill((int)(seed*13+7));
    return FoldLarge(values,length);
}
[MethodImpl(MethodImplOptions.NoInlining)]
static int FoldLarge(ReadOnlySpan<int> values,int result){
    for(int i=0;i<values.Length;i++){result=(result*31)^values[i];}return result;
}
public static int Heap(int length,int seed){
    if(length<0||length>257)return -193;
    int[] values=new int[259];
    for(int i=0;i<values.Length;i++)values[i]=(int)(seed+i*31);
    values.AsSpan(1,length).Fill((int)(seed*13+7));
    return FoldHeap(values,length);
}
[MethodImpl(MethodImplOptions.NoInlining)]
static int FoldHeap(ReadOnlySpan<int> values,int result){
    for(int i=0;i<values.Length;i++){result=(result*31)^values[i];}return result;
}
}

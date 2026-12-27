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
    if(manual){for(int i=0;i<view.Length;i++)view[i]=(int)(seed*13+7);}else{view.Fill((int)(seed*13+7));}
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
    if(manual){for(int i=0;i<view.Length;i++)view[i]=(byte)(seed*13+7);}else{view.Fill((byte)(seed*13+7));}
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
    if(manual){for(int i=0;i<view.Length;i++)view[i]=(char)(seed*13+7);}else{view.Fill((char)(seed*13+7));}
    return FoldChar(values,length);
}
[MethodImpl(MethodImplOptions.NoInlining)]
static int FoldChar(ReadOnlySpan<char> values,int result){
    for(int i=0;i<values.Length;i++){result=(result*31)^values[i];}return result;
}
public static int Pair(int length,int seed)=>WorkPair(length,seed,false);
public static int PairLoop(int length,int seed)=>WorkPair(length,seed,true);
static int WorkPair(int length,int seed,bool manual){
    Pair[] values=new Pair[length+2];
    for(int i=0;i<values.Length;i++)values[i]=new Pair{Tag=(byte)(seed+i*31),Flag=((seed+i)&1)!=0,X=seed+i*17};
    Span<Pair> view=values.AsSpan(1,length);
    if(manual){for(int i=0;i<view.Length;i++)view[i]=new Pair{Tag=(byte)(seed*13+7),Flag=(seed&1)!=0,X=seed^1515870810};}else{view.Fill(new Pair{Tag=(byte)(seed*13+7),Flag=(seed&1)!=0,X=seed^1515870810});}
    return FoldPair(values,length);
}
[MethodImpl(MethodImplOptions.NoInlining)]
static int FoldPair(ReadOnlySpan<Pair> values,int result){
    for(int i=0;i<values.Length;i++){result=(result*31)^values[i].Tag;result=(result*31)^(values[i].Flag?1:0);result=(result*31)^values[i].X;}return result;
}
public static int Clear(int length,int seed)=>WorkClear(length,seed,false);
public static int ClearLoop(int length,int seed)=>WorkClear(length,seed,true);
static int WorkClear(int length,int seed,bool manual){
    int[] values=new int[length+2];
    for(int i=0;i<values.Length;i++)values[i]=(int)(seed+i*31);
    Span<int> view=values.AsSpan(1,length);
    if(manual){for(int i=0;i<view.Length;i++)view[i]=0;}else{view.Clear();}
    return FoldClear(values,length);
}
[MethodImpl(MethodImplOptions.NoInlining)]
static int FoldClear(ReadOnlySpan<int> values,int result){
    for(int i=0;i<values.Length;i++){result=(result*31)^values[i];}return result;
}
public static int Nullable(int length,int seed)=>WorkNullable(length,seed,false);
public static int NullableLoop(int length,int seed)=>WorkNullable(length,seed,true);
static int WorkNullable(int length,int seed,bool manual){
    bool?[] values=new bool?[length+2];
    for(int i=0;i<values.Length;i++)values[i]=((seed+i)&1)!=0;
    Span<bool?> view=values.AsSpan(1,length);
    if(manual){for(int i=0;i<view.Length;i++)view[i]=default(bool?);}else{view.Clear();}
    return FoldNullable(values,length);
}
[MethodImpl(MethodImplOptions.NoInlining)]
static int FoldNullable(ReadOnlySpan<bool?> values,int result){
    for(int i=0;i<values.Length;i++){result=(result*31)^(values[i].HasValue?(values[i].Value?1:0):2);}return result;
}
public static int Tiny(int length,int seed)=>WorkTiny(length,seed,false);
public static int TinyLoop(int length,int seed)=>WorkTiny(length,seed,true);
static int WorkTiny(int length,int seed,bool manual){
    Tiny[] values=new Tiny[length+2];
    for(int i=0;i<values.Length;i++)values[i]=new Tiny{First=((seed+i)&1)!=0,Last=(((seed>>1)+i)&1)!=0};
    Span<Tiny> view=values.AsSpan(1,length);
    if(manual){for(int i=0;i<view.Length;i++)view[i]=new Tiny{First=(seed&1)!=0,Last=(seed&2)!=0};}else{view.Fill(new Tiny{First=(seed&1)!=0,Last=(seed&2)!=0});}
    return FoldTiny(values,length);
}
[MethodImpl(MethodImplOptions.NoInlining)]
static int FoldTiny(ReadOnlySpan<Tiny> values,int result){
    for(int i=0;i<values.Length;i++){result=(result*31)^(values[i].First?1:0);result=(result*31)^(values[i].Last?1:0);}return result;
}
public static int Padded(int length,int seed)=>WorkPadded(length,seed,false);
public static int PaddedLoop(int length,int seed)=>WorkPadded(length,seed,true);
static int WorkPadded(int length,int seed,bool manual){
    Padded[] values=new Padded[length+2];
    for(int i=0;i<values.Length;i++)values[i]=new Padded{X=seed+i*17,Tag=(byte)(seed+i*31)};
    Span<Padded> view=values.AsSpan(1,length);
    if(manual){for(int i=0;i<view.Length;i++)view[i]=new Padded{X=seed^1515870810,Tag=(byte)(seed*13+7)};}else{view.Fill(new Padded{X=seed^1515870810,Tag=(byte)(seed*13+7)});}
    return FoldPadded(values,length);
}
[MethodImpl(MethodImplOptions.NoInlining)]
static int FoldPadded(ReadOnlySpan<Padded> values,int result){
    for(int i=0;i<values.Length;i++){result=(result*31)^values[i].X;result=(result*31)^values[i].Tag;}return result;
}
public static int Nested(int length,int seed)=>WorkNested(length,seed,false);
public static int NestedLoop(int length,int seed)=>WorkNested(length,seed,true);
static int WorkNested(int length,int seed,bool manual){
    Nested[] values=new Nested[length+2];
    for(int i=0;i<values.Length;i++)values[i]=new Nested{Value=new Pair{Tag=(byte)(seed+i*31),Flag=((seed+i)&1)!=0,X=seed+i*17}};
    Span<Nested> view=values.AsSpan(1,length);
    if(manual){for(int i=0;i<view.Length;i++)view[i]=new Nested{Value=new Pair{Tag=(byte)(seed*13+7),Flag=(seed&1)!=0,X=seed^1515870810}};}else{view.Fill(new Nested{Value=new Pair{Tag=(byte)(seed*13+7),Flag=(seed&1)!=0,X=seed^1515870810}});}
    return FoldNested(values,length);
}
[MethodImpl(MethodImplOptions.NoInlining)]
static int FoldNested(ReadOnlySpan<Nested> values,int result){
    for(int i=0;i<values.Length;i++){result=(result*31)^values[i].Value.Tag;result=(result*31)^(values[i].Value.Flag?1:0);result=(result*31)^values[i].Value.X;}return result;
}
public static int Wide(int length,int seed)=>WorkWide(length,seed,false);
public static int WideLoop(int length,int seed)=>WorkWide(length,seed,true);
static int WorkWide(int length,int seed,bool manual){
    Wide[] values=new Wide[length+2];
    for(int i=0;i<values.Length;i++)values[i]=new Wide{A=new Pair{Tag=(byte)(seed+i*31),Flag=((seed+i)&1)!=0,X=seed+i*17},B=new Pair{Tag=(byte)(seed+i*13),Flag=((seed+i)&2)!=0,X=seed+i*29}};
    Span<Wide> view=values.AsSpan(1,length);
    if(manual){for(int i=0;i<view.Length;i++)view[i]=new Wide{A=new Pair{Tag=(byte)(seed*13+7),Flag=(seed&1)!=0,X=seed^1515870810},B=new Pair{Tag=(byte)(seed*13+10),Flag=(seed&2)!=0,X=seed^858993459}};}else{view.Fill(new Wide{A=new Pair{Tag=(byte)(seed*13+7),Flag=(seed&1)!=0,X=seed^1515870810},B=new Pair{Tag=(byte)(seed*13+10),Flag=(seed&2)!=0,X=seed^858993459}});}
    return FoldWide(values,length);
}
[MethodImpl(MethodImplOptions.NoInlining)]
static int FoldWide(ReadOnlySpan<Wide> values,int result){
    for(int i=0;i<values.Length;i++){result=(result*31)^values[i].A.Tag;result=(result*31)^(values[i].A.Flag?1:0);result=(result*31)^values[i].A.X;result=(result*31)^values[i].B.Tag;result=(result*31)^(values[i].B.Flag?1:0);result=(result*31)^values[i].B.X;}return result;
}
}
public struct Tiny {public bool First;public bool Last;}
public struct Padded {public int X;public byte Tag;}
public struct Nested {public Pair Value;}
public struct Wide {public Pair A;public Pair B;}

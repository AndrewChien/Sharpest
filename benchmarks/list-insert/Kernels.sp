using System.Collections.Generic;
class Leaf { public int Value; }
public static class Api {
public static int Scalar(int width,int index,int seed){
    width=width<0?0:width>256?256:width;index=index<0?0:index>width?width:index;
    List<int> values=new(width+1);
    for(int i=0;i<width;i++)values.Add((i*17+seed)&65535);
    values.Insert(item:((width*17+seed)&65535)^32768,index:index);
    int checksum=seed*31+values.Count;
    for(int i=0;i<values.Count;i++)checksum=checksum*31+values[i];
    return checksum;
}
public static int ScalarGrow(int width,int index,int seed){
    width=width<0?0:width>256?256:width;index=index<0?0:index>width?width:index;
    List<int> values=new(width);
    for(int i=0;i<width;i++)values.Add((i*17+seed)&65535);
    values.Insert(item:((width*17+seed)&65535)^32768,index:index);
    int checksum=seed*31+values.Count;
    for(int i=0;i<values.Count;i++)checksum=checksum*31+values[i];
    return checksum;
}
public static int Owned(int width,int index,int seed){
    width=width<0?0:width>256?256:width;index=index<0?0:index>width?width:index;
    List<Leaf> values=new(width+1);
    for(int i=0;i<width;i++)values.Add(new(){Value=(i*17+seed)&65535});
    values.Insert(item:new(){Value=((width*17+seed)&65535)^32768},index:index);
    int checksum=seed*31+values.Count;
    for(int i=0;i<values.Count;i++)checksum=checksum*31+values[i].Value;
    return checksum;
}
public static int OwnedGrow(int width,int index,int seed){
    width=width<0?0:width>256?256:width;index=index<0?0:index>width?width:index;
    List<Leaf> values=new(width);
    for(int i=0;i<width;i++)values.Add(new(){Value=(i*17+seed)&65535});
    values.Insert(item:new(){Value=((width*17+seed)&65535)^32768},index:index);
    int checksum=seed*31+values.Count;
    for(int i=0;i<values.Count;i++)checksum=checksum*31+values[i].Value;
    return checksum;
}
}

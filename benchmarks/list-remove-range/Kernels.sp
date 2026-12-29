using System.Collections.Generic;

class Leaf { public int Value; }
public static class Api {
    public static int Scalar(int width,int index,int count,int seed){
        width=width<0?0:width>256?256:width;
        index=index<0?0:index>width?width:index;
        count=count<0?0:count>width-index?width-index:count;
        int checksum=seed;List<int> values=new(width);
        for(int i=0;i<width;i++)values.Add((i*17+seed)&65535);
        for(int i=0;i<count;i++)checksum=checksum*31+values[index+i];
        values.RemoveRange(index,count);
        checksum=checksum*31+values.Count;
        for(int i=0;i<values.Count;i++)checksum=checksum*31+values[i];
        return checksum;
    }
    public static int ScalarRepeated(int width,int index,int count,int seed){
        width=width<0?0:width>256?256:width;
        index=index<0?0:index>width?width:index;
        count=count<0?0:count>width-index?width-index:count;
        int checksum=seed;List<int> values=new(width);
        for(int i=0;i<width;i++)values.Add((i*17+seed)&65535);
        for(int i=0;i<count;i++)checksum=checksum*31+values[index+i];
        for(int i=0;i<count;i++)values.RemoveAt(index);
        checksum=checksum*31+values.Count;
        for(int i=0;i<values.Count;i++)checksum=checksum*31+values[i];
        return checksum;
    }
    public static int Owned(int width,int index,int count,int seed){
        width=width<0?0:width>256?256:width;
        index=index<0?0:index>width?width:index;
        count=count<0?0:count>width-index?width-index:count;
        int checksum=seed;List<Leaf> values=new(width);
        for(int i=0;i<width;i++)values.Add(new(){Value=(i*17+seed)&65535});
        for(int i=0;i<count;i++)checksum=checksum*31+values[index+i].Value;
        values.RemoveRange(index,count);
        checksum=checksum*31+values.Count;
        for(int i=0;i<values.Count;i++)checksum=checksum*31+values[i].Value;
        return checksum;
    }
    public static int OwnedRepeated(int width,int index,int count,int seed){
        width=width<0?0:width>256?256:width;
        index=index<0?0:index>width?width:index;
        count=count<0?0:count>width-index?width-index:count;
        int checksum=seed;List<Leaf> values=new(width);
        for(int i=0;i<width;i++)values.Add(new(){Value=(i*17+seed)&65535});
        for(int i=0;i<count;i++)checksum=checksum*31+values[index+i].Value;
        for(int i=0;i<count;i++)values.RemoveAt(index);
        checksum=checksum*31+values.Count;
        for(int i=0;i<values.Count;i++)checksum=checksum*31+values[i].Value;
        return checksum;
    }
}

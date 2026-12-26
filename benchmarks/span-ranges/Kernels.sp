using System;
namespace Sharpest.SpanRangeProbe
{
    public readonly record struct FieldRange(int Start,int Length,bool IsQuoted);
    // Probe of the original CsvRow's ordinary/quoted paths only. No unescaping API.
    public readonly ref struct Row
    {
        private readonly ReadOnlySpan<char> _line;
        private readonly ReadOnlySpan<FieldRange> _ranges;
        public Row(ReadOnlySpan<char> line,ReadOnlySpan<FieldRange> ranges){_line=line;_ranges=ranges;}
        public ReadOnlySpan<char> GetSpan(int index)
        {
            if(index>=_ranges.Length)return ReadOnlySpan<char>.Empty;
            FieldRange range=_ranges[index];
            ReadOnlySpan<char> raw=_line.Slice(range.Start,range.Length);
            if(range.IsQuoted&&raw.Length>=2)return raw[1..^1];
            return raw;
        }
    }
    public static class Kernels
    {
        private static ReadOnlySpan<char> EmptyChain(int count)
        {
            if(count==0)return ReadOnlySpan<char>.Empty;
            return EmptyChain(count-1);
        }
        private static ReadOnlySpan<char> WindowView(ReadOnlySpan<char> data,int start,int tail)=>data[start..^tail];
        public static int Empty(int first,int second,int third)=>EmptyChain(first&7)[..^0].Length+first+second+third;
        public static int Window(ReadOnlySpan<char> data,int start,int tail)
        {
            var view=WindowView(data,start,tail);
            return view.Length==0?0:view[0]+view[^1]+view.Length;
        }
        public static int Retained(int length,int rounds,int seed)
        {
            if(length<0)return -1;
            char[] line=new char[length+2];line[0]='"';line[length+1]='"';
            for(int i=0;i<length;i++)line[i+1]=(char)(seed+i*17);
            FieldRange[] ranges={new(1,length,false),new(0,length+2,true)};
            Row row=new(line,ranges);
            int total=0;
            for(int r=0;r<(rounds&7);r++)
                for(int i=0;i<4;i++)
                {
                    var field=row.GetSpan(i);
                    total+=field.Length;
                    if(field.Length>0)total+=field[0]+field[^1];
                }
            return total;
        }
    }
}

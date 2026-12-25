using System;
namespace Sharpest.BorrowedAggregateProbe
{
    public readonly struct FieldRange
    {
        public int Start {get;}
        public int Length {get;}
        public FieldRange(int start,int length){Start=start;Length=length;}
    }
    public readonly ref struct BorrowedRow
    {
        private readonly ReadOnlySpan<char> _line;
        private readonly ReadOnlySpan<FieldRange> _ranges;
        public int RecordIndex {get;}
        public int LineNumber {get;}
        public int Tag {get;}
        public BorrowedRow(ReadOnlySpan<char> line,ReadOnlySpan<FieldRange> ranges,int recordIndex,int lineNumber,int tag)
        {
            _line=line;_ranges=ranges;RecordIndex=recordIndex;LineNumber=lineNumber;Tag=tag;
        }
        public int Count=>_ranges.Length;
        public ReadOnlySpan<char> GetSpan(int index)
        {
            FieldRange range=_ranges[index];
            return _line.Slice(range.Start,range.Length);
        }
    }
    public readonly ref struct SnapshotRow
    {
        private readonly ReadOnlySpan<char> _line;
        public int Value {get;}
        public SnapshotRow(ReadOnlySpan<char> line,int seed)
        {
            _line=line;Value=seed;
            Value=Capture(this,Value=seed+1);
        }
        private static int Capture(SnapshotRow snapshot,int next)=>snapshot.Value;
    }
    public static class Kernels
    {
        private static BorrowedRow Echo(BorrowedRow row)=>row;
        public static int Snapshot(int recordIndex,int lineNumber,int seed)
        {
            char[] empty=new char[0];SnapshotRow row=new(empty,seed);
            return recordIndex+lineNumber+row.Value;
        }
        public static int Metadata(int recordIndex,int lineNumber,int tag)
        {
            char[] line=new char[0];FieldRange[] ranges=new FieldRange[0];
            BorrowedRow row=new(line,ranges,recordIndex,lineNumber,tag);
            return Echo(row).RecordIndex+row.LineNumber+row.Tag;
        }
        public static int Retained(int length,int rounds,int seed)
        {
            if(length<0)return -1;
            char[] line=new char[length];
            FieldRange[] ranges=new FieldRange[length];
            for(int i=0;i<length;i++){line[i]=(char)(seed+i*17);ranges[i]=new FieldRange(i,1);}
            BorrowedRow row=new(line,ranges,seed,length,7);
            BorrowedRow copy=Echo(row);
            int total=0;
            for(int r=0;r<(rounds&7);r++)
                for(int i=0;i<copy.Count;i++)total+=copy.GetSpan(i)[0]+copy.RecordIndex+copy.LineNumber+copy.Tag;
            return total;
        }
    }
}

using System;
readonly ref struct Row
{
    private readonly ReadOnlySpan<char> _line;
    private readonly ReadOnlySpan<int> _starts;
    public int RecordIndex {get;}
    public Row(ReadOnlySpan<char> line,ReadOnlySpan<int> starts,int recordIndex)
    {
        _line=line;_starts=starts;RecordIndex=recordIndex;
    }
    public int Count=>_starts.Length;
    public ReadOnlySpan<char> GetSpan(int index)=>_line.Slice(_starts[index],1);
}
static class Program
{
    static Row Echo(Row row)=>row;
    public static int Main()
    {
        char[] line={'1',',','7'};int[] starts={0,2};
        Row original=new(line,starts,7);Row copy=Echo(original);
        ReadOnlySpan<char> field=copy.GetSpan(1);
        int result=field[0]=='7'&&original.Count==2&&copy.RecordIndex==7?0:1;
        line=new char[0];starts=new int[0];
        return result;
    }
}

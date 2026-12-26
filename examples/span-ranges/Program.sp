using System;
readonly ref struct Row
{
    readonly ReadOnlySpan<char> line;
    public Row(ReadOnlySpan<char> line){this.line=line;}
    public ReadOnlySpan<char> Field(bool missing)=>missing?ReadOnlySpan<char>.Empty:line[1..^1];
}
static class Program
{
    static ReadOnlySpan<char> Empty()=>ReadOnlySpan<char>.Empty;
    static int Main()
    {
        char[] input={'"','7','"'};
        Row row=new(input);
        var field=row.Field(false);
        if(field.Length!=1||field[^1]!='7')return 1;
        if(row.Field(true).Length!=0||Empty()[..^0].Length!=0)return 2;
        return 0;
    }
}

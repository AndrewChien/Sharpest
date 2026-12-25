static class Program
{
    static int Main()
    {
        char[] input={'a',';','"','b',';','c','"',';','"','d','"','"','e','"'};
        CsvFieldRange[] fields=new CsvFieldRange[3];
        CsvOptions options=new() { Delimiter=';', QuoteChar='"', EscapeChar='"' };
        bool overflow;
        int errorCode,errorPosition;
        int count=CsvTokenizer.SplitLine(input,fields,in options,out overflow,out errorCode,out errorPosition);
        if(count!=3 || overflow || errorCode!=0 || errorPosition!=0) return 1;
        if(fields[0].Start!=0 || fields[0].Length!=1 || fields[0].IsQuoted) return 2;
        if(fields[1].Start!=2 || fields[1].Length!=5 || !fields[1].IsQuoted || fields[1].NeedsUnescape) return 3;
        if(fields[2].Start!=8 || fields[2].Length!=6 || !fields[2].IsQuoted || !fields[2].NeedsUnescape) return 4;
        return 0;
    }
}

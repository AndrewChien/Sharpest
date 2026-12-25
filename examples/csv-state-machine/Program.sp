static class Program
{
    static int Main()
    {
        char[] input={'a',';','"','b',';','c','"',';','"','d','"','"','e','"'};
        CsvFieldRange[] fields=new CsvFieldRange[3];
        CsvOptions options=new() { Delimiter=';', QuoteChar='"', EscapeChar='"' };
        bool overflow;
        CsvParseError? error;
        int count=CsvTokenizer.SplitLine(input,fields,in options,7,9,out overflow,out error);
        if(count!=3 || overflow || error is not null) return 1;
        if(fields[0].Start!=0 || fields[0].Length!=1 || fields[0].IsQuoted) return 2;
        if(fields[1].Start!=2 || fields[1].Length!=5 || !fields[1].IsQuoted || fields[1].NeedsUnescape) return 3;
        if(fields[2].Start!=8 || fields[2].Length!=6 || !fields[2].IsQuoted || !fields[2].NeedsUnescape) return 4;
        char[] invalid={'"','a','"','x'};
        count=CsvTokenizer.SplitLine(invalid,fields,in options,7,9,out overflow,out error);
        if(count!=0 || overflow || error is null) return 5;
        CsvParseError detail=error.Value;
        if(CsvTokenizer.FormatError(invalid,in detail)!="Unexpected character 'x' after closing quote at position 4.") return 6;
        return 0;
    }
}

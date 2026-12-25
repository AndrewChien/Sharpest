using TinyCsvParser.Native;
using TinyCsvParser.Models;

static class Program
{
    static int Main()
    {
        char[] line={'"','a','"','x'};
        CsvFieldRange[] ranges=new CsvFieldRange[2];
        CsvOptions options=new(){Delimiter=';',QuoteChar='"',EscapeChar='"'};
        bool overflow;
        CsvMappingError? error;
        int count=CsvTokenizer.SplitLine(line,ranges,in options,7,9,out overflow,out error);
        if(count!=0||overflow||error is null)return 1;
        CsvMappingError detail=(CsvMappingError)error;
        string display=detail.ToString();
        return detail.RecordIndex==7&&detail.LineNumber==9&&detail.ColumnIndex==0&&
            detail.Value=="Unexpected character 'x' after closing quote at position 4."&&
            display=="Error at Column 0: Unexpected character 'x' after closing quote at position 4."?0:2;
    }
}

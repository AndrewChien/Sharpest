using TinyCsvParser.Models;

public static class OptionKernels
{
    static int Field(in CsvOptions value,int field)
    {
        switch(field)
        {
            case 0:return value.Delimiter;
            case 1:return value.QuoteChar;
            case 2:return value.EscapeChar;
            case 3:return value.SkipHeader?1:0;
            case 4:return value.CommentCharacter.HasValue?1:0;
            case 5:return value.CommentCharacter.HasValue?(int)value.CommentCharacter.Value:-1;
            default:return -1;
        }
    }

    public static int Preset(int kind,int field)
    {
        var value=kind==0?CsvOptions.Default:CsvOptions.Rfc4180;
        return Field(in value,field);
    }

    public static int Omitted(int delimiter,int field)
    {
        CsvOptions value=new((char)delimiter,'"','"');
        return Field(in value,field);
    }

    public static int Explicit(int delimiter,int comment,int enabled,int field)
    {
        CsvOptions value=new((char)delimiter,'"','"',CommentCharacter:comment<0?null:(char)comment,SkipHeader:enabled!=0);
        return Field(in value,field);
    }
}

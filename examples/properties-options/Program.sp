readonly record struct Options(char Delimiter,bool SkipHeader=false,char? CommentCharacter=null)
{
    public static Options Default=>new(';');
    public static Options Commented { get => new(';',CommentCharacter:'#'); }
}

static class Program
{
    static int Main()
    {
        var options=Options.Commented;
        Options zero=new();
        return options.Delimiter==';'&&!options.SkipHeader&&options.CommentCharacter.HasValue&&
            options.CommentCharacter.Value=='#'&&Options.Default.CommentCharacter is null&&zero.Delimiter==0?0:1;
    }
}

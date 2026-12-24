using System;

static class Program
{
    static int Main()
    {
        string literal="A中😀";
        byte[] bytes={65,228,184,173,240,159,152,128};
        var result=string.FromUtf8(bytes);
        if(result.IsErr) return 1;
        string text=result.Unwrap();
        if(text!=literal || text.ByteLength!=8 || text.RuneCount!=3) return 2;
        var view=text.AsBytes();
        if(view[0]!=65) return 3;
        var invalid=string.FromUtf8(new byte[] {65,255});
        if(!invalid.IsErr || invalid.UnwrapErr()!=1) return 4;
        string joined=text+"B";
        if(joined!="A中😀B" || text!=literal) return 5;
        text=text+text;
        if(text.ByteLength!=16 || text.RuneCount!=6) return 6;
        return 0;
    }
}

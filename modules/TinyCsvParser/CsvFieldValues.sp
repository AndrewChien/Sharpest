using System;
using Sharpest.Text;

namespace TinyCsvParser.Native;

public static class CsvFieldValues
{
    // Keep an immutable field value independently of the reader and scratch.
    public static Utf16String ReadOwned(in CsvBufferReader reader,int index)
    {
        if(index>=reader.CurrentFieldCount())return Utf16String.Empty;
        var ranges=reader.CurrentRanges();
        if(!ranges[index].NeedsUnescape)
        {
            char[] empty=new char[0];
            return Utf16String.FromChars(reader.CurrentField(index,empty));
        }
        char[] data=new char[reader.CurrentFieldLength(index)];
        reader.CurrentField(index,data);
        return Utf16String.FromArray(data);
    }
}

using System;
using Sharpest.CompilerServices;

namespace Sharpest.Text;

// Immutable UTF-16 code units with unique ownership, including lone surrogates.
public struct Utf16String
{
    private char[] _data;

    public static Utf16String Empty=>FromArray(new char[0]);
    public static Utf16String FromArray(char[] data)=>new Utf16String {_data=data};

    public static Utf16String FromChars(ReadOnlySpan<char> source)
    {
        char[] data=new char[source.Length];
        for(int i=0;i<source.Length;i++)data[i]=source[i];
        return FromArray(data);
    }

    public readonly int Length=>_data.Length;
    public readonly char this[int index]=>_data[index];
    [ReadOnlyReceiver] public ReadOnlySpan<char> AsSpan()=>_data;
    [ReadOnlyReceiver] public Utf16String Clone()=>FromChars(AsSpan());

    // Consume the wrapper and transfer its allocation without copying.
    public static char[] IntoArray(Utf16String value)=>value._data;
}

// Licensed under the MIT license. See LICENSE file in the project root for full license information.


namespace TinyCsvParser.Models;

public readonly record struct CsvOptions(
    char Delimiter,
    char QuoteChar,
    char EscapeChar,
    bool SkipHeader = false,
    char? CommentCharacter = null
)
{
    public static CsvOptions Default => new(';', '"', '\\', false, null);

    public static CsvOptions Rfc4180 => new(';', '"', '"', false, null);
}



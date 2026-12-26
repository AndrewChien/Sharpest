// Derived from TinyCsvParser BoolConverter, MIT; Philipp Wagner and Contributors.
// Ordinal tokens borrow caller-owned UTF-16 storage for the converter's lifetime.
using System;
using Sharpest.Text;

namespace TinyCsvParser.Native;

public readonly ref struct OrdinalBoolConverter
{
    private readonly ReadOnlySpan<char> _trueValue;
    private readonly ReadOnlySpan<char> _falseValue;

    public OrdinalBoolConverter(ReadOnlySpan<char> trueValue, ReadOnlySpan<char> falseValue)
    {
        _trueValue=trueValue;
        _falseValue=falseValue;
    }

    public bool TryConvert(ReadOnlySpan<char> data, out bool value)
        =>Utf16Parser.TryParseBooleanOrdinal(data,_trueValue,_falseValue,out value);

    public bool TryConvertNullable(ReadOnlySpan<char> data, out bool? value)
        =>Utf16Parser.TryParseNullableBooleanOrdinal(data,_trueValue,_falseValue,out value);
}

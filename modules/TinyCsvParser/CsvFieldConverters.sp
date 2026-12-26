using System;
using Sharpest.Text;

namespace TinyCsvParser.Native;

public interface ICsvFieldConverter<T>
{
    [Sharpest.CompilerServices.ReadOnlyReceiver]
    bool TryConvert(ReadOnlySpan<char> input, out T value);
}

public readonly struct Int32FieldConverter : ICsvFieldConverter<int>
{
    public bool TryConvert(ReadOnlySpan<char> input, out int value)
        => Utf16Parser.TryParseInt32(input, out value);
}

public readonly struct BooleanFieldConverter : ICsvFieldConverter<bool>
{
    public bool TryConvert(ReadOnlySpan<char> input, out bool value)
        => Utf16Parser.TryParseBoolean(input, out value);
}

public readonly struct NullableBooleanFieldConverter : ICsvFieldConverter<bool?>
{
    public bool TryConvert(ReadOnlySpan<char> input, out bool? value)
        => Utf16Parser.TryParseNullableBoolean(input, out value);
}

public readonly struct NullableInt32FieldConverter : ICsvFieldConverter<int?>
{
    public bool TryConvert(ReadOnlySpan<char> input, out int? value)
        => Utf16Parser.TryParseNullableInt32(input, out value);
}

public static class CsvFieldConversion
{
    public static bool TryConvert<TConverter, TValue>(in TConverter converter,
        ReadOnlySpan<char> input, out TValue value) where TConverter : ICsvFieldConverter<TValue>
        => converter.TryConvert(input, out value);
}

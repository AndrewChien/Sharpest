using System;

namespace TinyCsvParser.Native;

public interface ICsvFieldMapping<T> : ICsvFieldConverter<T>
{
    [Sharpest.CompilerServices.ReadOnlyReceiver]
    int ColumnIndex { get; }
}

public readonly struct CsvFieldMapping<TConverter, TValue> : ICsvFieldMapping<TValue>
    where TConverter : ICsvFieldConverter<TValue>
{
    private readonly TConverter _converter;
    public int ColumnIndex { get; }

    public CsvFieldMapping(int columnIndex, TConverter converter)
    {
        ColumnIndex = columnIndex;
        _converter = converter;
    }

    public bool TryConvert(ReadOnlySpan<char> input, out TValue value)
        => _converter.TryConvert(input, out value);
}

public static class CsvFieldMapping
{
    public static bool TryMap<TMapping, TValue>(in TMapping mapping, CsvRow row,
        Span<char> scratch, out TValue value) where TMapping : ICsvFieldMapping<TValue>
        => mapping.TryConvert(row.GetSpan(mapping.ColumnIndex, scratch), out value);
}

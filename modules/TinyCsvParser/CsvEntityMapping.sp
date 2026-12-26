using System;
using Sharpest;

namespace TinyCsvParser.Native;

public readonly record struct CsvEntityMappingError(int RecordIndex, int LineNumber, int ColumnIndex);

public interface ICsvEntityFactory<TEntity>
{
    [Sharpest.CompilerServices.ReadOnlyReceiver]
    TEntity Create();
}

public interface ICsvMemberSetter<TEntity, TValue>
{
    [Sharpest.CompilerServices.ReadOnlyReceiver]
    void Set(ref TEntity entity, TValue value);
}

public interface ICsvEntityMapping<TEntity>
{
    [Sharpest.CompilerServices.ReadOnlyReceiver]
    bool TryMap(CsvRow row, Span<char> scratch, out TEntity entity, out int failedColumn);
}

public readonly struct CsvEntitySeed<TFactory, TEntity> : ICsvEntityMapping<TEntity>
    where TFactory : ICsvEntityFactory<TEntity>
{
    private readonly TFactory _factory;

    public CsvEntitySeed(TFactory factory) { _factory = factory; }

    public bool TryMap(CsvRow row, Span<char> scratch, out TEntity entity, out int failedColumn)
    {
        entity = _factory.Create();
        failedColumn = -1;
        return true;
    }
}

public readonly struct CsvEntityField<TPrevious, TMapping, TSetter, TEntity, TValue> : ICsvEntityMapping<TEntity>
    where TPrevious : ICsvEntityMapping<TEntity>
    where TMapping : ICsvFieldMapping<TValue>
    where TSetter : ICsvMemberSetter<TEntity, TValue>
{
    private readonly TPrevious _previous;
    private readonly TMapping _mapping;
    private readonly TSetter _setter;

    public CsvEntityField(TPrevious previous, TMapping mapping, TSetter setter)
    {
        _previous = previous;
        _mapping = mapping;
        _setter = setter;
    }

    public bool TryMap(CsvRow row, Span<char> scratch, out TEntity entity, out int failedColumn)
    {
        if (!_previous.TryMap(row, scratch, out entity, out failedColumn)) return false;
        int column = _mapping.ColumnIndex;
        TValue value;
        if (!_mapping.TryConvert(row.GetSpan(column, scratch), out value))
        {
            failedColumn = column;
            return false;
        }
        _setter.Set(ref entity, value);
        return true;
    }
}

public static class CsvEntityMapping<TEntity>
{
    public static CsvEntitySeed<TFactory, TEntity> Start<TFactory>(TFactory factory)
        where TFactory : ICsvEntityFactory<TEntity> => new(factory);

    public static CsvEntityField<TPrevious, CsvFieldMapping<TConverter, TValue>, TSetter, TEntity, TValue>
        Append<TPrevious, TConverter, TValue, TSetter>(TPrevious previous,
            CsvFieldMapping<TConverter, TValue> mapping, TSetter setter)
        where TPrevious : ICsvEntityMapping<TEntity>
        where TConverter : ICsvFieldConverter<TValue>
        where TSetter : ICsvMemberSetter<TEntity, TValue> => new(previous, mapping, setter);

    public static Result<TEntity, CsvEntityMappingError> Map<TMapping>(in TMapping mapping,
        CsvRow row, Span<char> scratch) where TMapping : ICsvEntityMapping<TEntity>
    {
        TEntity entity;
        int failedColumn;
        if (mapping.TryMap(row, scratch, out entity, out failedColumn))
            return Result<TEntity, CsvEntityMappingError>.Ok(entity);
        return Result<TEntity, CsvEntityMappingError>.Err(new(row.RecordIndex, row.LineNumber, failedColumn));
    }
}

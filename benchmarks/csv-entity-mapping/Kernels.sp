using System;
using Sharpest;
using Sharpest.Text;
using TinyCsvParser.Models;
using TinyCsvParser.Native;

public struct Parsed { public int Number; public bool Flag; }
public readonly struct Factory : ICsvEntityFactory<Parsed> { public Parsed Create() => new(); }
public readonly struct NumberSetter : ICsvMemberSetter<Parsed, int> { public void Set(ref Parsed entity, int value) { entity.Number = value; } }
public readonly struct FlagSetter : ICsvMemberSetter<Parsed, bool> { public void Set(ref Parsed entity, bool value) { entity.Flag = value; } }

public static class EntityProbe
{
    private static Result<Parsed, CsvEntityMappingError> Apply(CsvRow row, Span<char> scratch, int order)
    {
        var seed = CsvEntityMapping<Parsed>.Start(new Factory());
        if (order == 0)
        {
            var first = CsvEntityMapping<Parsed>.Append(seed, new CsvFieldMapping<Int32FieldConverter, int>(0, new()), new NumberSetter());
            var mapping = CsvEntityMapping<Parsed>.Append(first, new CsvFieldMapping<BooleanFieldConverter, bool>(1, new()), new FlagSetter());
            return CsvEntityMapping<Parsed>.Map(in mapping, row, scratch);
        }
        var flag = CsvEntityMapping<Parsed>.Append(seed, new CsvFieldMapping<BooleanFieldConverter, bool>(1, new()), new FlagSetter());
        var reverse = CsvEntityMapping<Parsed>.Append(flag, new CsvFieldMapping<Int32FieldConverter, int>(0, new()), new NumberSetter());
        return CsvEntityMapping<Parsed>.Map(in reverse, row, scratch);
    }
    private static Result<Parsed, CsvEntityMappingError> ApplyDirect(CsvRow row, Span<char> scratch, int order)
    {
        Parsed entity = new();
        for (int step = 0; step < 2; step++)
        {
            int column = order == 0 ? step : 1 - step;
            if (column == 0)
            {
                int value;
                if (!Utf16Parser.TryParseInt32(row.GetSpan(column, scratch), out value))
                    return Result<Parsed, CsvEntityMappingError>.Err(new(row.RecordIndex, row.LineNumber, column));
                entity.Number = value;
            }
            else
            {
                bool value;
                if (!Utf16Parser.TryParseBoolean(row.GetSpan(column, scratch), out value))
                    return Result<Parsed, CsvEntityMappingError>.Err(new(row.RecordIndex, row.LineNumber, column));
                entity.Flag = value;
            }
        }
        return Result<Parsed, CsvEntityMappingError>.Ok(entity);
    }
    private static int Run(ReadOnlySpan<char> input, int split, int flags, int order, bool mapped,
        out int number, out int flag, out int record, out int line, out int column)
    {
        CsvFieldRange[] ranges = { new(0, split, (flags & 1) != 0, (flags & 2) != 0), new(split, input.Length - split, (flags & 4) != 0, (flags & 8) != 0) };
        CsvRow row = new(input, ranges, CsvOptions.Default, 17, 23);
        char[] scratch = new char[input.Length];
        var result = mapped ? Apply(row, scratch, order) : ApplyDirect(row, scratch, order);
        number = 0; flag = 0; record = -1; line = -1; column = -1;
        if (result.IsErr)
        {
            var error = result.UnwrapErr();
            record = error.RecordIndex; line = error.LineNumber; column = error.ColumnIndex;
            return 0;
        }
        Parsed entity = result.Unwrap();
        number = entity.Number; flag = entity.Flag ? 1 : 0;
        return 1;
    }
    public static int Map(ReadOnlySpan<char> input, int split, int flags, int order,
        out int number, out int flag, out int record, out int line, out int column)
        => Run(input, split, flags, order, true, out number, out flag, out record, out line, out column);
    public static int Direct(ReadOnlySpan<char> input, int split, int flags, int order,
        out int number, out int flag, out int record, out int line, out int column)
        => Run(input, split, flags, order, false, out number, out flag, out record, out line, out column);
    public static int Buffer(int count, int order)
    {
        char[] input = new char[count + 4];
        for (int i = 0; i < count; i++) input[i] = '7';
        input[count] = 'T'; input[count + 1] = 'r'; input[count + 2] = 'u'; input[count + 3] = 'e';
        int number, flag, record, line, column;
        int status = Map(input, count, 0, order, out number, out flag, out record, out line, out column);
        return status * 3 + number + flag;
    }
    public static int DirectBuffer(int count, int order)
    {
        char[] input = new char[count + 4];
        for (int i = 0; i < count; i++) input[i] = '7';
        input[count] = 'T'; input[count + 1] = 'r'; input[count + 2] = 'u'; input[count + 3] = 'e';
        int number, flag, record, line, column;
        int status = Direct(input, count, 0, order, out number, out flag, out record, out line, out column);
        return status * 3 + number + flag;
    }
}

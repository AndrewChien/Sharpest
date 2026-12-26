using System;
using System.Collections.Generic;
using Sharpest.Text;
using TinyCsvParser.Models;
using TinyCsvParser.Native;

struct Person { public int Id; public bool Active; public Utf16String Name; }
readonly struct PersonFactory : ICsvEntityFactory<Person>
{
    public Person Create() => new() { Name = Utf16String.Empty };
}
readonly struct IdSetter : ICsvMemberSetter<Person, int>
{
    public void Set(ref Person entity, int value) { entity.Id = value; }
}
readonly struct ActiveSetter : ICsvMemberSetter<Person, bool>
{
    public void Set(ref Person entity, bool value) { entity.Active = value; }
}
readonly struct NameSetter : ICsvMemberSetter<Person, Utf16String>
{
    public void Set(ref Person entity, Utf16String value) { entity.Name = value; }
}
readonly struct TextConverter : ICsvFieldConverter<Utf16String>
{
    public bool TryConvert(ReadOnlySpan<char> input, out Utf16String value)
    {
        value = Utf16String.FromChars(input);
        return true;
    }
}
static class Program
{
    public static int Main()
    {
        var seed = CsvEntityMapping<Person>.Start(new PersonFactory());
        var id = CsvEntityMapping<Person>.Append(seed, new CsvFieldMapping<Int32FieldConverter, int>(0, new()), new IdSetter());
        var active = CsvEntityMapping<Person>.Append(id, new CsvFieldMapping<BooleanFieldConverter, bool>(1, new()), new ActiveSetter());
        var mapping = CsvEntityMapping<Person>.Append(active, new CsvFieldMapping<TextConverter, Utf16String>(2, new()), new NameSetter());
        var options = new CsvOptions(',', '"', '\\', false, null);
        var reader = CsvBufferReader.Create(new char[] {'7', ',', 'T', 'r', 'u', 'e', ',', 'A', '\n', 'x', ',', 'F', 'a', 'l', 's', 'e', ',', 'B', '\n', '8', ',', 'F', 'a', 'l', 's', 'e', ',', 'C'}, options, 3);
        List<Person> saved = new();
        char[] scratch = new char[4];
        CsvMappingError? parseError;
        int errors = 0;
        while (reader.MoveNext(out parseError))
        {
            if (parseError is not null) return 1;
            CsvRow row = new(reader.CurrentText(), reader.CurrentRanges(), options, reader.CurrentRecordIndex(), reader.CurrentLineNumber());
            var result = CsvEntityMapping<Person>.Map(in mapping, row, scratch);
            if (result.IsErr)
            {
                var error = result.UnwrapErr();
                if (error.RecordIndex != 1 || error.LineNumber != 2 || error.ColumnIndex != 0) return 2;
                errors++;
            }
            else saved.Add(result.Unwrap());
        }
        reader.Reset(new char[0]);
        if (errors != 1 || saved.Count != 2) return 3;
        if (saved[0].Id != 7 || !saved[0].Active || saved[0].Name[0] != 'A') return 4;
        if (saved[1].Id != 8 || saved[1].Active || saved[1].Name[0] != 'C') return 5;
        return 0;
    }
}

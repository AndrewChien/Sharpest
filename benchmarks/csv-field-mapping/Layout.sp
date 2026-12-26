using TinyCsvParser.Native;

struct MappingLayout
{
    public CsvFieldMapping<Int32FieldConverter,int> Integer;
    public CsvFieldMapping<NullableInt32FieldConverter,int?> NullableInteger;
}

static class LayoutProbe
{
    static int Main()=>0;
}

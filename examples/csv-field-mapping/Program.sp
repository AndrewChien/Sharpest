using System;
using TinyCsvParser.Models;
using TinyCsvParser.Native;

static class Program
{
    static int Main()
    {
        char[] line={'7',',','"','4','2','"',',','T','r','u','e'};
        CsvFieldRange[] ranges={new(0,1,false,false),new(2,4,true,false),new(7,4,false,false)};
        CsvRow row=new(line,ranges,CsvOptions.Rfc4180,0,1);
        CsvFieldMapping<Int32FieldConverter,int> id=new(0,new());
        CsvFieldMapping<Int32FieldConverter,int> amount=new(1,new());
        CsvFieldMapping<BooleanFieldConverter,bool> active=new(2,new());
        CsvFieldMapping<NullableInt32FieldConverter,int?> missing=new(3,new());
        char[] scratch=new char[4];
        int idValue,amountValue;bool activeValue;int? missingValue;
        if(!CsvFieldMapping.TryMap<CsvFieldMapping<Int32FieldConverter,int>,int>(in id,row,scratch,out idValue))return 1;
        if(!CsvFieldMapping.TryMap<CsvFieldMapping<Int32FieldConverter,int>,int>(in amount,row,scratch,out amountValue))return 2;
        if(!CsvFieldMapping.TryMap<CsvFieldMapping<BooleanFieldConverter,bool>,bool>(in active,row,scratch,out activeValue))return 3;
        if(!CsvFieldMapping.TryMap<CsvFieldMapping<NullableInt32FieldConverter,int?>,int?>(in missing,row,scratch,out missingValue))return 4;
        return idValue==7&&amountValue==42&&activeValue&&missingValue is null?0:5;
    }
}

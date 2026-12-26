using System;
using TinyCsvParser.Native;

static class Program
{
    static int Main()
    {
        char[] input={' ','-','7',' '};
        Int32FieldConverter number=new();
        int value;
        if (!CsvFieldConversion.TryConvert<Int32FieldConverter,int>(in number,input,out value) || value!=-7) return 1;
        char[] flag={'T','r','U','e'};
        BooleanFieldConverter boolean=new();
        bool result;
        if (!CsvFieldConversion.TryConvert<BooleanFieldConverter,bool>(in boolean,flag,out result) || !result) return 2;
        char[] empty={};
        NullableBooleanFieldConverter nullable=new();
        bool? optional;
        if (!CsvFieldConversion.TryConvert<NullableBooleanFieldConverter,bool?>(in nullable,empty,out optional) || optional is not null) return 3;
        return 0;
    }
}

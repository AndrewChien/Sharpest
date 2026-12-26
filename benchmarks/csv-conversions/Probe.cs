using System.Runtime.InteropServices;
using System.Security.Cryptography;
using TinyCsvParser.TypeConverters;

public static class CsvConversionProbe
{
    public delegate int Parser(ReadOnlySpan<char> input,int mode,out int value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    public delegate int NativeParser(nint input,int length,int mode,nint output);
    public sealed record Report(string Implementation,int Inputs,int Outputs,int Accepted,int Nulls,string ResultsSHA256);
    private static readonly BoolConverter boolean=new();
    private static readonly NullableBoolConverter optionalBoolean=new();
    private static readonly NullableInt32Converter optionalInteger=new();

    public static IEnumerable<string> Boundaries()
    {
        foreach(string value in new[]{"","true","false","TrUe","FaLsE"," true","true ","\tfalse","false\r\n",
            "true\0","\0true","falſe","TRUEFALSE","1","0","+1","-1","+","-","2147483647","-2147483648",
            "2147483648","-2147483649","1\0","1 \0","1\0 "," \t","\u0085","\u00a0","\u1680\u2000\u3000",
            "\u00a01","1\u2000","\u180e","\u200b","\ufeff","\0","\0 "," \0","\ud800","\udfff","😀","tr\"ue"})
            yield return value;
        foreach(string token in new[]{"true","false"})
            for(int mask=0;mask<(1<<token.Length);mask++)
                yield return new string(token.Select((c,i)=>(mask&(1<<i))==0?c:(char)(c-32)).ToArray());
    }

    public static IEnumerable<string> Inputs()
    {
        foreach(string input in Boundaries()) yield return input;
        foreach(string input in Utf16Int32Probe.Inputs()) yield return input;
        // All code units in every position of the two case-insensitive tokens.
        for(int code=0;code<=char.MaxValue;code++)
            foreach(string token in new[]{"true","false"})
                for(int at=0;at<token.Length;at++)
                {
                    char[] input=token.ToCharArray();input[at]=(char)code;
                    yield return new string(input);
                }
        foreach(int length in new[]{17,256,4096,65536})
        {
            yield return new string('\u3000',length);
            yield return new string(' ',length)+"true";
            yield return new string(' ',length)+"+7\0";
        }
    }

    public static int Original(ReadOnlySpan<char> input,int mode,out int value)
    {
        value=0;
        if(mode==0)
        {
            bool success=boolean.TryConvert(input,out bool parsed);
            value=parsed?1:0;return success?1:0;
        }
        if(mode==1)
        {
            if(!optionalBoolean.TryConvert(input,out bool? parsed)) return 0;
            if(parsed is null) return 1;
            value=parsed.Value?1:0;return 2;
        }
        if(mode==2)
        {
            if(!optionalInteger.TryConvert(input,out int? parsed)) return 0;
            if(parsed is null) return 1;
            value=parsed.Value;return 2;
        }
        return -1;
    }

    public static Report Validate(Parser parser,string implementation,Stream? records=null)
    {
        int count=0,accepted=0,nulls=0;
        using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        using var encoded=new MemoryStream();
        using var writer=new BinaryWriter(encoded);
        foreach(string input in Inputs())
        {
            encoded.Position=0;encoded.SetLength(0);
            writer.Write(input.Length);
            foreach(char unit in input)writer.Write((ushort)unit);
            for(int mode=0;mode<3;mode++)
            {
                int expected=Original(input,mode,out int expectedValue);
                int value=123456789,status=parser(input,mode,out value);
                if(status!=expected||value!=expectedValue)
                    throw new InvalidOperationException($"{implementation} differs at input {count}, mode {mode}: {status}/{value} vs {expected}/{expectedValue}");
                writer.Write(status);writer.Write(value);
                if(status!=0)accepted++;
                if(mode!=0&&status==1)nulls++;
            }
            writer.Flush();
            var record=encoded.GetBuffer().AsSpan(0,checked((int)encoded.Length));
            hash.AppendData(record);records?.Write(record);
            count++;
        }
        return new(implementation,count,count*3,accepted,nulls,Convert.ToHexString(hash.GetHashAndReset()));
    }

    public static Report Run(string path,string implementation,Stream? records=null)
    {
        nint module=NativeLibrary.Load(path),output=Marshal.AllocHGlobal(4);
        try
        {
            var parse=Marshal.GetDelegateForFunctionPointer<NativeParser>(NativeLibrary.GetExport(module,"convert"));
            int Call(ReadOnlySpan<char> input,int mode,out int value)
            {
                char[] data=input.ToArray();var pin=GCHandle.Alloc(data,GCHandleType.Pinned);
                try
                {
                    Marshal.WriteInt32(output,123456789);
                    int status=parse(data.Length==0?0:pin.AddrOfPinnedObject(),data.Length,mode,output);
                    if(!input.SequenceEqual(data))throw new InvalidOperationException("Input changed");
                    value=Marshal.ReadInt32(output);return status;
                }
                finally {pin.Free();}
            }
            var report=Validate(Call,implementation,records);
            CheckAliasing(parse);
            return report;
        }
        finally {Marshal.FreeHGlobal(output);NativeLibrary.Free(module);}
    }

    private static void CheckAliasing(NativeParser parse)
    {
        nint buffer=Marshal.AllocHGlobal(64);
        try
        {
            foreach(string text in new[]{"","true","false","  ","-7","bad","1\0"})
                foreach(int mode in new[]{0,1,2})foreach(int offset in new[]{0,4})
                {
                    for(int i=0;i<64;i++)Marshal.WriteByte(buffer,i,0x5a);
                    for(int i=0;i<text.Length;i++)Marshal.WriteInt16(buffer,i*2,(short)text[i]);
                    int expected=Original(text,mode,out int value);
                    if(parse(buffer,text.Length,mode,buffer+offset)!=expected||Marshal.ReadInt32(buffer+offset)!=value||Marshal.ReadInt32(buffer+60)!=0x5a5a5a5a)
                        throw new InvalidOperationException("Foreign output overlap differs");
                }
            Marshal.WriteInt32(buffer+32,123);
            if(parse(buffer,0,9,buffer+32)!=-1||Marshal.ReadInt32(buffer+32)!=0)
                throw new InvalidOperationException("Unknown wrapper mode differs");
        }
        finally {Marshal.FreeHGlobal(buffer);}
    }
}

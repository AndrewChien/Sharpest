using System.Runtime.InteropServices;
using System.Security.Cryptography;
using TinyCsvParser.TypeConverters;

public static class OrdinalConversionProbe
{
    public sealed record Input(string Data,string Truth,string Falsehood);
    public delegate int Parser(ReadOnlySpan<char> data,ReadOnlySpan<char> truth,ReadOnlySpan<char> falsehood,int mode,out int value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    public delegate int NativeParser(nint data,int length,nint truth,int truthLength,nint falsehood,int falseLength,int mode,nint output);
    public sealed record Report(string Implementation,int Inputs,int Outputs,int Accepted,int Nulls,string SHA256);

    public static IEnumerable<Input> Boundaries()
    {
        foreach(var tokens in new[]{("ThisIsTrue","ThisIsFalse"),("Yes","No"),("1","0"),("same","same"),
            ("",""),("","No"),("Yes",""),(" ","\u3000"),("\0","\0x"),("中\ud800","中\udfff"),
            ("😀","😁"),("é","e\u0301")})
            foreach(string input in new[]{tokens.Item1,tokens.Item2,""," ","\u3000","\0","ThisIsTrue","thisistrue",
                "ThisIsFalse","thisisfalse","Yes","yes","No","NO","1","0","same","same ","\ud800","\udfff"}.Distinct())
                yield return new(input,tokens.Item1,tokens.Item2);
    }

    public static IEnumerable<Input> Inputs()
    {
        foreach(var item in Boundaries())yield return item;
        for(int code=0;code<=char.MaxValue;code++)
        {
            string unit=new((char)code,1),other=new((char)((code+1)&65535),1);
            yield return new(unit,unit,other);yield return new(unit,other,unit);
            yield return new(unit,unit,unit);yield return new(other,unit,unit);
            yield return new(unit,"",unit);yield return new(unit,unit,"");
            yield return new("",unit,unit);yield return new(unit,"","");
            for(int position=0;position<5;position++)
            {
                char[] input=(position<3?"Yes":"No").ToCharArray();
                input[position<3?position:position-3]=(char)code;
                yield return new(new string(input),"Yes","No");
            }
        }
        foreach(int length in new[]{0,1,7,17,257,4096,65536})
        {
            string prefix=new('中',length),truth=prefix+"\ud800",falsehood=prefix+"\udfff";
            yield return new(truth,truth,falsehood);yield return new(falsehood,truth,falsehood);
            yield return new(prefix,truth,falsehood);yield return new(prefix+"x",truth,falsehood);
            yield return new(new string('\u3000',length),new string('\u3000',length),"");
        }
    }

    public static int Original(ReadOnlySpan<char> data,ReadOnlySpan<char> truth,ReadOnlySpan<char> falsehood,int mode,out int value)
    {
        value=0;
        if(mode==0)
        {
            bool success=new BoolConverter(truth.ToString(),falsehood.ToString(),StringComparison.Ordinal).TryConvert(data,out bool parsed);
            value=parsed?1:0;return success?1:0;
        }
        if(mode==1)
        {
            if(!new NullableBoolConverter(truth.ToString(),falsehood.ToString(),StringComparison.Ordinal).TryConvert(data,out bool? parsed))return 0;
            if(parsed is null)return 1;value=parsed.Value?1:0;return 2;
        }
        return -1;
    }

    public static Report Validate(Parser parser,string implementation,Stream? records=null)
    {
        int inputs=0,accepted=0,nulls=0;
        using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        using var buffer=new MemoryStream();using var writer=new BinaryWriter(buffer);
        foreach(var item in Inputs())
        {
            buffer.Position=0;buffer.SetLength(0);
            foreach(string text in new[]{item.Data,item.Truth,item.Falsehood})
            {writer.Write(text.Length);foreach(char unit in text)writer.Write((ushort)unit);}
            for(int mode=0;mode<2;mode++)
            {
                int expected=Original(item.Data,item.Truth,item.Falsehood,mode,out int expectedValue);
                int status=parser(item.Data,item.Truth,item.Falsehood,mode,out int value);
                if(status!=expected||value!=expectedValue)throw new InvalidOperationException($"{implementation}: input {inputs}, mode {mode}: {status}/{value} vs {expected}/{expectedValue}");
                writer.Write(status);writer.Write(value);accepted+=status!=0?1:0;nulls+=mode==1&&status==1?1:0;
            }
            writer.Flush();var record=buffer.GetBuffer().AsSpan(0,checked((int)buffer.Length));hash.AppendData(record);records?.Write(record);inputs++;
        }
        return new(implementation,inputs,inputs*2,accepted,nulls,Convert.ToHexString(hash.GetHashAndReset()));
    }

    public static Report Run(string path,string label,Stream? records=null)
    {
        using var native=new Native(path);
        int Call(ReadOnlySpan<char> data,ReadOnlySpan<char> truth,ReadOnlySpan<char> falsehood,int mode,out int value)
        {native.Set(data.ToString(),truth.ToString(),falsehood.ToString());int status=native.Invoke(mode,out value);native.CheckUnchanged();return status;}
        var report=Validate(Call,label,records);native.CheckAliasing();return report;
    }

    public sealed class Native:IDisposable
    {
        private readonly nint module,output;
        private readonly NativeParser parse;
        private readonly GCHandle[] pins=new GCHandle[3];
        private readonly char[][] arrays=[[],[],[]];
        private string[] expected=["","",""];
        public Native(string path)
        {module=NativeLibrary.Load(Path.GetFullPath(path));output=Marshal.AllocHGlobal(4);parse=Marshal.GetDelegateForFunctionPointer<NativeParser>(NativeLibrary.GetExport(module,"convert"));}
        public void Set(string data,string truth,string falsehood)
        {
            string[] texts=[data,truth,falsehood];
            expected=texts;
            for(int i=0;i<3;i++){if(pins[i].IsAllocated)pins[i].Free();arrays[i]=texts[i].ToCharArray();pins[i]=GCHandle.Alloc(arrays[i],GCHandleType.Pinned);}
        }
        public int Invoke(int mode,out int value)
        {
            nint Pointer(int index)=>arrays[index].Length==0?0:pins[index].AddrOfPinnedObject();
            Marshal.WriteInt32(output,123);
            int status=parse(Pointer(0),arrays[0].Length,Pointer(1),arrays[1].Length,Pointer(2),arrays[2].Length,mode,output);
            value=Marshal.ReadInt32(output);return status;
        }
        public void CheckUnchanged()
        {for(int i=0;i<3;i++)if(!arrays[i].AsSpan().SequenceEqual(expected[i]))throw new InvalidOperationException("Borrowed input changed");}
        public void CheckAliasing()
        {
            nint memory=Marshal.AllocHGlobal(384);
            try
            {
                foreach(var item in Boundaries().Take(50))foreach(int mode in new[]{0,1})foreach(int target in new[]{0,1,2})foreach(int offset in new[]{0,4})
                {
                    string[] text=[item.Data,item.Truth,item.Falsehood];
                    for(int i=0;i<384;i++)Marshal.WriteByte(memory,i,0x5a);
                    for(int i=0;i<3;i++)for(int j=0;j<text[i].Length;j++)Marshal.WriteInt16(memory+i*128,j*2,(short)text[i][j]);
                    int expected=Original(item.Data,item.Truth,item.Falsehood,mode,out int expectedValue);
                    nint destination=memory+target*128+offset;
                    int status=parse(memory,text[0].Length,memory+128,text[1].Length,memory+256,text[2].Length,mode,destination);
                    if(status!=expected||Marshal.ReadInt32(destination)!=expectedValue||Marshal.ReadInt32(memory+380)!=0x5a5a5a5a)throw new InvalidOperationException("Overlapping output differs");
                }
                Marshal.WriteInt32(memory+380,123);
                if(parse(0,0,0,0,0,0,9,memory+380)!=-1||Marshal.ReadInt32(memory+380)!=0)throw new InvalidOperationException("Invalid mode differs");
            }
            finally{Marshal.FreeHGlobal(memory);}
        }
        public void Dispose(){foreach(var pin in pins)if(pin.IsAllocated)pin.Free();Marshal.FreeHGlobal(output);NativeLibrary.Free(module);}
    }
}

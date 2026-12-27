using System.Runtime.InteropServices;
using System.Text;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class UtfTranscodeBufferTests
{
    private static readonly UTF8Encoding Strict=new(false,true);
    private static string Input(string name)=>File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"TestInputs",name+".sp"));
    private static string Libraries=>"using System;"+Input("Utf8").Replace("using System;","")+Input("UtfTranscoder").Replace("using System;","").Replace("namespace Sharpest.Text;","namespace Sharpest.Text{")+"}";
    private static (Array Output,int Error) Expected(Array source)
    {
        try{return(source is byte[] bytes?Strict.GetChars(bytes):Strict.GetBytes((char[])source),-1);}
        catch(DecoderFallbackException e){return(Array.Empty<char>(),e.Index);}
        catch(EncoderFallbackException e){return(Array.Empty<byte>(),e.Index);}
    }
    private static string Literal(Array data)=>data is byte[] bytes?"new byte[]{"+string.Join(",",bytes)+"}":"new char[]{"+string.Join(",",((char[])data).Select(c=>"(char)"+(int)c))+"}";
    private static string Source(string body)=>"using System;static class Program{public static int Main(){"+body+"}}";
    public static IEnumerable<object[]> Cases()
    {
        foreach(int kind in new[]{0,1})
        {
            var inputs=new List<Array>();
            foreach(string text in new[]{"","A","中","😀","\0\ufeffe\u0301\uffff",new string('A',17)+"😀中"})
                inputs.Add(kind==0?Strict.GetBytes(text):text.ToCharArray());
            if(kind==0)inputs.AddRange(new Array[]{new byte[]{65,128},new byte[]{65,237,160,128},new byte[]{240,144,128},new byte[]{244,144,128,128}});
            else inputs.AddRange(new Array[]{new char[]{'A','\ud800'},new char[]{'A','\udfff'},new char[]{'\ud800','x'},new char[]{'\udfff','\ud800'}});
            foreach(Array input in inputs)
            {
                var expected=Expected(input);
                foreach(int capacity in new[]{0,Math.Max(0,expected.Output.Length-1),expected.Output.Length,expected.Output.Length+3}.Distinct())
                    yield return [kind,kind==0?Convert.ToHexString((byte[])input):string.Join(",",((char[])input).Select(c=>(int)c)),capacity];
            }
        }
    }
    [Theory] [MemberData(nameof(Cases))]
    public void Strict_conversion_preserves_entire_destination_on_failure(int kind,string data,int capacity)
    {
        Array input=kind==0?Convert.FromHexString(data):data.Length==0?Array.Empty<char>():data.Split(',').Select(v=>(char)int.Parse(v)).ToArray();
        var expected=Expected(input);bool success=expected.Error<0&&capacity>=expected.Output.Length;
        string type=kind==0?"char":"byte",sentinel=kind==0?"(char)42330":"(byte)165",method=kind==0?"TryDecodeUtf8Into":"TryEncodeUtf8Into";
        string body=$$"""
            var input={{Literal(input)}};var expected={{Literal(expected.Output)}};
            {{type}}[] output=new {{type}}[{{capacity+4}}];
            for(int i=0;i<output.Length;i++)output[i]={{sentinel}};
            int written=67,error=68;
            bool valid=Sharpest.Text.UtfTranscoder.{{method}}(input,output.AsSpan(2,{{capacity}}),out written,out error);
            if(valid!={{(success?"true":"false")}}||written!={{(success?expected.Output.Length:0)}}||error!={{expected.Error}})return 1;
            for(int i=0;i<output.Length;i++)
                if(output[i]!=(valid&&i>=2&&i<2+expected.Length?expected[i-2]:{{sentinel}}))return 2;
            output[0]={{sentinel}};
            return 0;
            """;
        string source=Source(body);Assert.Equal(0,CSharpDifferentialTests.ExecuteCSharp(source,Libraries));
        var c=UtfTranscoderTests.Compile(source);Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        var actual=c.InterpretWithResources();int allocations=1+(input.Length>0?1:0)+(expected.Output.Length>0?1:0);
        Assert.Equal(0,actual.ExitCode);Assert.Equal(allocations,actual.AllocationCount);Assert.Equal(allocations,actual.DropCount);
    }
    [Fact]
    public void Stack_and_reusable_views_need_no_conversion_allocation()
    {
        const string body="""
            Span<byte> source=stackalloc byte[]{65,240,159,152,128};
            Span<char> text=stackalloc char[5];Span<byte> bytes=stackalloc byte[7];
            int written,error;
            for(int repeat=0;repeat<3;repeat++){
                text.Fill('x');bytes.Fill((byte)7);
                if(!Sharpest.Text.UtfTranscoder.TryDecodeUtf8Into(source,text,out written,out error)||written!=3||error!=-1)return 1;
                if(text[0]!='A'||text[1]!=(char)55357||text[2]!=(char)56832||text[3]!='x'||text[4]!='x')return 2;
                if(!Sharpest.Text.UtfTranscoder.TryEncodeUtf8Into(text.Slice(0,written),bytes,out written,out error)||written!=5||error!=-1)return 3;
                if(!bytes.Slice(0,5).SequenceEqual(source)||bytes[5]!=7||bytes[6]!=7)return 4;
            }
            if(!Sharpest.Text.UtfTranscoder.TryDecodeUtf8Into(ReadOnlySpan<byte>.Empty,Span<char>.Empty,out written,out error)||written!=0||error!=-1)return 5;
            if(!Sharpest.Text.UtfTranscoder.TryEncodeUtf8Into(ReadOnlySpan<char>.Empty,Span<byte>.Empty,out written,out error)||written!=0||error!=-1)return 6;
            return 0;
            """;
        string source=Source(body);Assert.Equal(0,CSharpDifferentialTests.ExecuteCSharp(source,Libraries));
        var c=UtfTranscoderTests.Compile(source);Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        var result=c.InterpretWithResources();Assert.Equal(0,result.ExitCode);Assert.Equal(0,result.AllocationCount);Assert.Equal(0,result.DropCount);
    }
    [Theory]
    [InlineData("byte[] b={65};char[] c={'x'};ReadOnlySpan<char> target=c;int w,e;Sharpest.Text.UtfTranscoder.TryDecodeUtf8Into(b,target,out w,out e);return 0;")]
    [InlineData("char[] c={'A'};byte[] b={7};ReadOnlySpan<byte> target=b;int w,e;Sharpest.Text.UtfTranscoder.TryEncodeUtf8Into(c,target,out w,out e);return 0;")]
    [InlineData("byte[] b={65};char[] c={'x'};int w;Sharpest.Text.UtfTranscoder.TryDecodeUtf8Into(b,c,out w,out w);return 0;")]
    public void Existing_exclusive_and_output_rules_apply(string body)
    {
        var c=UtfTranscoderTests.Compile(Source(body));Assert.False(c.Success);Assert.Throws<InvalidOperationException>(()=>c.EmitLlvm());
    }
    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Native_full_unicode_capacity_matrix_and_invalid_input_preserve_sentinels(bool optimize)
    {
        var c=UtfTranscoderTests.Compile(Input("UtfTranscodeBufferKernels"),library:true);Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildLibraryAsync(c,Path.Combine(directory.Path,"utf-buffer.dll"),[new("decode","Api.Decode"),new("encode","Api.Encode")],optimize);
        nint module=NativeLibrary.Load(build.LibraryPath);
        try
        {
            var decode=Marshal.GetDelegateForFunctionPointer<ConvertCheck>(NativeLibrary.GetExport(module,"decode"));
            var encode=Marshal.GetDelegateForFunctionPointer<ConvertCheck>(NativeLibrary.GetExport(module,"encode"));
            void Run(ConvertCheck check,Array input)
            {
                var expected=Expected(input);var a=GCHandle.Alloc(input,GCHandleType.Pinned);var b=GCHandle.Alloc(expected.Output,GCHandleType.Pinned);
                try
                {
                    foreach(int capacity in new[]{0,Math.Max(0,expected.Output.Length-1),expected.Output.Length,expected.Output.Length+1}.Distinct())
                        Assert.Equal(0,check(a.AddrOfPinnedObject(),input.Length,b.AddrOfPinnedObject(),expected.Output.Length,capacity,expected.Error));
                }
                finally{b.Free();a.Free();}
            }
            var scalars=new StringBuilder();
            for(int scalar=0;scalar<=0x110000;scalar++)
            {
                if(scalar<0x110000&&(scalar<0xD800||scalar>0xDFFF))scalars.Append(char.ConvertFromUtf32(scalar));
                if(scalars.Length>=256||scalar==0x110000)
                {
                    char[] units=scalars.ToString().ToCharArray();Run(decode,Strict.GetBytes(units));Run(encode,units);scalars.Clear();
                }
            }
            for(int unit=0;unit<65536;unit++)Run(encode,new char[]{(char)unit});
            foreach(object[] row in UtfTranscoderTests.DecodeCases())Run(decode,Convert.FromHexString((string)row[0]));
            foreach(object[] row in UtfTranscoderTests.EncodeCases())Run(encode,((string)row[0]).Length==0?Array.Empty<char>():((string)row[0]).Split(',').Select(v=>(char)int.Parse(v)).ToArray());
        }
        finally{NativeLibrary.Free(module);}
    }
    internal static IEnumerable<(string Source,string[] Events)> ResourceTraces()
    {
        string Source(string body)=>Libraries+"static class Program{public static int Main(){"+body+"}}";
        yield return(Source("byte[] b={65};char[] c={'x'};int w,e;Sharpest.Text.UtfTranscoder.TryDecodeUtf8Into(b,c,out w,out e);return 0;"),["a1:1","a2:2","d2","d1"]);
        yield return(Source("char[] c={'中'};byte[] b={7,7};int w,e;Sharpest.Text.UtfTranscoder.TryEncodeUtf8Into(c,b,out w,out e);return 0;"),["a1:2","a2:2","d2","d1"]);
        yield return(Source("byte[] b={65,255};Span<char> c=stackalloc char[1];int w,e;Sharpest.Text.UtfTranscoder.TryDecodeUtf8Into(b,c,out w,out e);return 0;"),["a1:2","d1"]);
        yield return(Source("char[] c={'A',(char)55296};Span<byte> b=stackalloc byte[0];int w,e;Sharpest.Text.UtfTranscoder.TryEncodeUtf8Into(c,b,out w,out e);return 0;"),["a1:4","d1"]);
        yield return(Source("Span<byte> b=stackalloc byte[]{65};Span<char> c=stackalloc char[1];int w,e;for(int i=0;i<3;i++)Sharpest.Text.UtfTranscoder.TryDecodeUtf8Into(b,c,out w,out e);return 0;"),[]);
        yield return(Source("Span<char> c=stackalloc char[]{'中'};Span<byte> b=stackalloc byte[3];int w,e;Sharpest.Text.UtfTranscoder.TryEncodeUtf8Into(c,b,out w,out e);return 0;"),[]);
    }
    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Native_readonly_guard_pages_and_empty_inaccessible_inputs(bool optimize)
    {
        var c=UtfTranscoderTests.Compile(Input("UtfTranscodeBufferKernels"),library:true);Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildLibraryAsync(c,Path.Combine(directory.Path,"utf-buffer-guard.dll"),[new("decode","Api.Decode"),new("encode","Api.Encode")],optimize);
        nint module=NativeLibrary.Load(build.LibraryPath);
        try
        {
            var decode=Marshal.GetDelegateForFunctionPointer<ConvertCheck>(NativeLibrary.GetExport(module,"decode"));
            var encode=Marshal.GetDelegateForFunctionPointer<ConvertCheck>(NativeLibrary.GetExport(module,"encode"));
            int page=Environment.SystemPageSize;nint storage=VirtualAlloc(0,(nuint)(page*3),0x3000,0x04);Assert.NotEqual(0,storage);
            try
            {
                Assert.True(VirtualProtect(storage,(nuint)page,0x01,out _));Assert.True(VirtualProtect(storage+page*2,(nuint)page,0x01,out _));
                foreach(int width in new[]{1,2})foreach(int length in Enumerable.Range(0,35).Concat(new[]{63,64,65,127,128,129}))foreach(bool end in new[]{false,true})
                {
                    nint data=storage+page+(end?page-length*width:0);Assert.True(VirtualProtect(storage+page,(nuint)page,0x04,out _));
                    for(int i=0;i<length;i++)if(width==1)Marshal.WriteByte(data,i,65);else Marshal.WriteInt16(data,i*2,0x4E2D);
                    Assert.True(VirtualProtect(storage+page,(nuint)page,0x02,out _));
                    Array expected=width==1?new string('A',length).ToCharArray():Strict.GetBytes(new string('中',length));
                    var pin=GCHandle.Alloc(expected,GCHandleType.Pinned);
                    try
                    {
                        foreach(int capacity in new[]{0,Math.Max(0,expected.Length-1),expected.Length,expected.Length+2}.Distinct())
                            Assert.Equal(0,(width==1?decode:encode)(data,length,pin.AddrOfPinnedObject(),expected.Length,capacity,-1));
                    }
                    finally{pin.Free();}
                    if(length>0)
                    {
                        Assert.True(VirtualProtect(storage+page,(nuint)page,0x04,out _));
                        if(width==1)Marshal.WriteByte(data,length-1,240);else Marshal.WriteInt16(data,(length-1)*2,unchecked((short)0xD800));
                        Assert.True(VirtualProtect(storage+page,(nuint)page,0x02,out _));
                        Assert.Equal(0,(width==1?decode:encode)(data,length,0,0,0,length-1));
                        Assert.Equal(0,(width==1?decode:encode)(data,length,0,0,length*3+2,length-1));
                    }
                }
                Assert.Equal(0,decode(storage,0,0,0,0,-1));Assert.Equal(0,encode(storage+page*2,0,0,0,3,-1));
            }
            finally{Assert.True(VirtualFree(storage,0,0x8000));}
        }
        finally{NativeLibrary.Free(module);}
    }
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int ConvertCheck(nint source,int length,nint expected,int expectedLength,int capacity,int error);
    [DllImport("kernel32",SetLastError=true)] private static extern nint VirtualAlloc(nint address,nuint size,uint type,uint protection);
    [DllImport("kernel32",SetLastError=true)] private static extern bool VirtualProtect(nint address,nuint size,uint protection,out uint old);
    [DllImport("kernel32",SetLastError=true)] private static extern bool VirtualFree(nint address,nuint size,uint type);
}

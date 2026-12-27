using System.Runtime.InteropServices;
using System.Text;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class UtfTranscoderTests
{
    private static readonly UTF8Encoding Strict=new(false,true);
    private static string Input(string name)=>File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"TestInputs",name+".sp"));
    private static string Libraries=>"using System;"+Input("Utf8").Replace("using System;","")+Input("UtfTranscoder").Replace("using System;","").Replace("namespace Sharpest.Text;","namespace Sharpest.Text{")+"}";
    internal static Compilation Compile(string source,bool library=false)
    {
        SourceFile[] files=[new("Utf8.sp",Input("Utf8")),new("UtfTranscoder.sp",Input("UtfTranscoder")),new("probe.sp",source)];
        return library?Compilation.CreateLibrary(files):Compilation.Create(files);
    }
    public static IEnumerable<object[]> DecodeCases()
    {
        foreach(var row in Utf8Tests.Cases())yield return [(string)row[0]];
        foreach(int length in new[]{1,7,15,16,17,31,32,33,65})
            foreach(string suffix in new[]{"00","C280","E4B8AD","F48FBFBF","EDA080","80","F09080"})
                yield return [new string('4',length*2)+suffix];
    }
    public static IEnumerable<object[]> EncodeCases()
    {
        foreach(string value in new[]{"","ASCII","\0","中","😀","\ufeffa\ufffe\uffff","e\u0301","\ud800","\udfff","a\ud800","a\udfff","\ud800x","\ud800\ud800","\udc00\ud800","\udbff\udfff"})
            yield return [string.Join(",",value.Select(c=>(int)c))];
        var random=new Random(860086);
        for(int i=0;i<36;i++)
        {
            var value=new List<int>();
            for(int j=0;j<i+1;j++)value.AddRange(char.ConvertFromUtf32(random.Next(0xD800)).Select(c=>(int)c));
            if(i%3==0)value.Add(0xD800);else value.AddRange(char.ConvertFromUtf32(random.Next(0x10000,0x110000)).Select(c=>(int)c));
            yield return [string.Join(",",value)];
        }
    }
    private static (char[] Output,int Error) Decode(byte[] source)
    {
        try{return(Strict.GetChars(source),-1);}catch(DecoderFallbackException e){return([],e.Index);}
    }
    private static (byte[] Output,int Error) Encode(char[] source)
    {
        try{return(Strict.GetBytes(source),-1);}catch(EncoderFallbackException e){return([],e.Index);}
    }
    private static string Bytes(byte[] data)=>"new byte[]{"+string.Join(",",data)+"}";
    private static string Chars(char[] data)=>"new char[]{"+string.Join(",",data.Select(c=>"(char)"+(int)c))+"}";
    private static char[] Units(string data)=>data.Length==0?[]:data.Split(',').Select(v=>(char)int.Parse(v)).ToArray();
    private static string Body(bool decode,string input,string expected,int error)=>$$"""
        using System;
        static class Program{public static int Main(){
            var source={{input}};var expected={{expected}};
            {{(decode?"char[]":"byte[]")}} result;int error;
            bool valid=Sharpest.Text.UtfTranscoder.{{(decode?"TryDecodeUtf8":"TryEncodeUtf8")}}(source,out result,out error);
            if(valid!={{(error<0?"true":"false")}}||error!={{error}}||result.Length!=expected.Length)return 1;
            for(int i=0;i<result.Length;i++)if(result[i]!=expected[i])return 2;
            return 0;
        }
        }
        """;
    [Theory] [MemberData(nameof(DecodeCases))]
    public void Strict_decode_matches_dotnet_and_initializes_failure(string hex)
    {
        byte[] input=Convert.FromHexString(hex);var expected=Decode(input);
        Check(Body(true,Bytes(input),Chars(expected.Output),expected.Error),(input.Length>0?1:0)+(expected.Output.Length>0?2:0));
    }
    [Theory] [MemberData(nameof(EncodeCases))]
    public void Strict_encode_matches_dotnet_and_initializes_failure(string units)
    {
        char[] input=Units(units);var expected=Encode(input);
        Check(Body(false,Chars(input),Bytes(expected.Output),expected.Error),(input.Length>0?1:0)+(expected.Output.Length>0?2:0));
    }
    private static void Check(string source,int allocations)
    {
        Assert.Equal(0,CSharpDifferentialTests.ExecuteCSharp(source,Libraries));
        var c=Compile(source);Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        var actual=c.InterpretWithResources();Assert.Equal(0,actual.ExitCode);
        Assert.Equal(allocations,actual.AllocationCount);Assert.Equal(allocations,actual.DropCount);
    }
    [Fact]
    public void Slices_output_independence_replacement_and_temporary_lifetimes()
    {
        Check("""
            using System;
            static class Program{public static int Main(){
                byte[] source={255,65,240,159,152,128,255};char[] result={'x'};int error;
                if(!Sharpest.Text.UtfTranscoder.TryDecodeUtf8(source.AsSpan(1,5),out result,out error)||error!=-1)return 1;
                source[1]=66;if(result[0]!='A'||result.Length!=3||source[0]!=255||source[6]!=255)return 2;
                byte[] bytes={7};if(!Sharpest.Text.UtfTranscoder.TryEncodeUtf8(result,out bytes,out error)||bytes.Length!=5)return 3;
                result[0]='C';if(bytes[0]!=65)return 4;
                if(Sharpest.Text.UtfTranscoder.TryDecodeUtf8(source.AsSpan(5,2),out result,out error)||error!=0||result.Length!=0)return 5;
                if(Sharpest.Text.UtfTranscoder.TryEncodeUtf8(new char[]{'a',(char)55296},out bytes,out error)||error!=1||bytes.Length!=0)return 6;
                return 0;
            }}
            """,6);
    }
    [Theory]
    [InlineData("byte[] b={65};char[] c;int e;ReadOnlySpan<byte> s=b;Sharpest.Text.UtfTranscoder.TryDecodeUtf8(s,out c,out e);b=new byte[0];return s.Length;")]
    [InlineData("char[] c={'a'};byte[] b;int e;ReadOnlySpan<char> s=c;Sharpest.Text.UtfTranscoder.TryEncodeUtf8(s,out b,out e);c=new char[0];return s.Length;")]
    [InlineData("byte[] b={65};char[] c;int e;Sharpest.Text.UtfTranscoder.TryDecodeUtf8(b,out c,out e);char[] moved=c;return c.Length;")]
    public void Existing_borrow_and_move_rules_apply(string body)
    {
        var c=Compile("using System;static class Program{static int Main(){"+body+"}}");
        Assert.False(c.Success);Assert.Throws<InvalidOperationException>(()=>c.EmitLlvm());
    }
    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Native_full_unicode_domain_invalid_inputs_slices_and_read_only_guard_pages(bool optimize)
    {
        var c=Compile(Input("UtfTranscodeKernels"),library:true);Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildLibraryAsync(c,Path.Combine(directory.Path,"utf-transcode.dll"),[new("decode","Api.Decode"),new("encode","Api.Encode")],optimize);
        nint module=NativeLibrary.Load(build.LibraryPath);
        try
        {
            var decode=Marshal.GetDelegateForFunctionPointer<ConvertCheck>(NativeLibrary.GetExport(module,"decode"));
            var encode=Marshal.GetDelegateForFunctionPointer<ConvertCheck>(NativeLibrary.GetExport(module,"encode"));
            void Pair(char[] chars){byte[] bytes=Strict.GetBytes(chars);Run(decode,bytes,chars,-1);Run(encode,chars,bytes,-1);}
            var all=new char[0x10000-0x800+2*0x100000];int at=0;
            for(int i=0;i<65536;i++)if(i<0xD800||i>0xDFFF)all[at++]=(char)i;
            for(int high=0xD800;high<=0xDBFF;high++)for(int low=0xDC00;low<=0xDFFF;low++){all[at++]=(char)high;all[at++]=(char)low;}
            Assert.Equal(all.Length,at);Pair(all);
            for(int value=0;value<65536;value++)
            {
                char[] input=[(char)value];var expected=Encode(input);Run(encode,input,expected.Output,expected.Error);
            }
            for(int high=0xD800;high<=0xDBFF;high++)foreach(int next in new[]{0,0xD7FF,0xD800,0xDBFF,0xE000,0xFFFF})
                Run(encode,new char[]{'a',(char)high,(char)next},Array.Empty<byte>(),1);
            foreach(var item in DecodeCases())
            {
                byte[] input=Convert.FromHexString((string)item[0]);var expected=Decode(input);Run(decode,input,expected.Output,expected.Error);
            }
            for(int value=0;value<256;value++)
            {
                byte[] input=[(byte)value];var expected=Decode(input);Run(decode,input,expected.Output,expected.Error);
            }
            foreach(var item in EncodeCases())
            {
                char[] input=Units((string)item[0]);var expected=Encode(input);Run(encode,input,expected.Output,expected.Error);
            }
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
                    try{Assert.Equal(0,(width==1?decode:encode)(data,length,pin.AddrOfPinnedObject(),expected.Length,-1));}
                    finally{pin.Free();}
                    if(length>0)
                    {
                        Assert.True(VirtualProtect(storage+page,(nuint)page,0x04,out _));
                        if(width==1)Marshal.WriteByte(data,length-1,240);else Marshal.WriteInt16(data,(length-1)*2,unchecked((short)0xD800));
                        Assert.True(VirtualProtect(storage+page,(nuint)page,0x02,out _));
                        Assert.Equal(0,(width==1?decode:encode)(data,length,0,0,length-1));
                    }
                }
                Assert.Equal(0,decode(storage,0,0,0,-1));Assert.Equal(0,encode(storage+page*2,0,0,0,-1));
            }
            finally{Assert.True(VirtualFree(storage,0,0x8000));}
        }
        finally{NativeLibrary.Free(module);}
    }
    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Native_ascii_prefix_block_positions_and_all_high_bytes(bool optimize)
    {
        var c=Compile(Input("UtfTranscodeKernels"),library:true);Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildLibraryAsync(c,Path.Combine(directory.Path,"ascii-prefix.dll"),[new("decode","Api.Decode"),new("encode","Api.Encode")],optimize);
        nint module=NativeLibrary.Load(build.LibraryPath);
        try
        {
            var decode=Marshal.GetDelegateForFunctionPointer<ConvertCheck>(NativeLibrary.GetExport(module,"decode"));
            for(int length=0;length<=65;length++)
            {
                byte[] prefix=Enumerable.Range(0,length).Select(i=>(byte)(i*31&127)).ToArray();
                foreach(string hex in new[]{"","C280","E4B8AD","F48FBFBF","80","C080","EDA080","F4908080","F09080C0"})
                {
                    byte[] input=[..prefix,..Convert.FromHexString(hex)];var expected=Decode(input);
                    Run(decode,input,expected.Output,expected.Error);
                }
                for(int lead=128;lead<256;lead++)
                {
                    byte[] input=[..prefix,(byte)lead,128,128,128,65];var expected=Decode(input);
                    Run(decode,input,expected.Output,expected.Error);
                }
            }
        }
        finally{NativeLibrary.Free(module);}
    }
    private static void Run(ConvertCheck check,Array input,Array expected,int error)
    {
        var a=GCHandle.Alloc(input,GCHandleType.Pinned);var b=GCHandle.Alloc(expected,GCHandleType.Pinned);
        try{Assert.Equal(0,check(a.AddrOfPinnedObject(),input.Length,b.AddrOfPinnedObject(),expected.Length,error));}
        finally{b.Free();a.Free();}
    }
    internal static IEnumerable<(string Source,string[] Events)> ResourceTraces()
    {
        string Source(string body)=>Libraries+"static class Program{public static int Main(){"+body+"return 0;}}";
        yield return(Source("char[] text;int e;Sharpest.Text.UtfTranscoder.TryDecodeUtf8(new byte[0],out text,out e);"),[]);
        yield return(Source("byte[] bytes;int e;Sharpest.Text.UtfTranscoder.TryEncodeUtf8(new char[0],out bytes,out e);"),[]);
        yield return(Source("byte[] input={240,159,152,128};char[] text;int e;Sharpest.Text.UtfTranscoder.TryDecodeUtf8(input,out text,out e);"),["a1:4","a2:4","d2","d1"]);
        yield return(Source("char[] input={(char)55357,(char)56832};byte[] bytes;int e;Sharpest.Text.UtfTranscoder.TryEncodeUtf8(input,out bytes,out e);"),["a1:4","a2:4","d2","d1"]);
        yield return(Source("byte[] input={65,237,160,128};char[] text;int e;Sharpest.Text.UtfTranscoder.TryDecodeUtf8(input,out text,out e);"),["a1:4","d1"]);
        yield return(Source("char[] input={'a',(char)55296};byte[] bytes;int e;Sharpest.Text.UtfTranscoder.TryEncodeUtf8(input,out bytes,out e);"),["a1:4","d1"]);
        yield return(Source("char[] text={'x'};int e;Sharpest.Text.UtfTranscoder.TryDecodeUtf8(new byte[]{255},out text,out e);"),["a1:2","a2:1","d1","d2"]);
        yield return(Source("byte[] bytes={7};int e;Sharpest.Text.UtfTranscoder.TryEncodeUtf8(new char[]{'a',(char)55296},out bytes,out e);"),["a1:1","a2:4","d1","d2"]);
        yield return(Source("byte[] input=new byte[33];char[] text;int e;Sharpest.Text.UtfTranscoder.TryDecodeUtf8(input,out text,out e);"),["a1:33","a2:66","d2","d1"]);
        yield return(Source("byte[] input=new byte[17];input[16]=255;char[] text={'x'};int e;Sharpest.Text.UtfTranscoder.TryDecodeUtf8(input,out text,out e);"),["a1:17","a2:2","d2","d1"]);
        yield return(Source("byte[] input=new byte[18];input[16]=194;input[17]=128;char[] text;int e;Sharpest.Text.UtfTranscoder.TryDecodeUtf8(input,out text,out e);"),["a1:18","a2:34","d2","d1"]);
    }
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int ConvertCheck(nint input,int length,nint expected,int expectedLength,int error);
    [DllImport("kernel32",SetLastError=true)] private static extern nint VirtualAlloc(nint address,nuint size,uint type,uint protection);
    [DllImport("kernel32",SetLastError=true)] private static extern bool VirtualProtect(nint address,nuint size,uint protection,out uint old);
    [DllImport("kernel32",SetLastError=true)] private static extern bool VirtualFree(nint address,nuint size,uint type);
}

using System.Runtime.InteropServices;
using System.Text;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class UtfTranscodeAsciiTests
{
    private static readonly UTF8Encoding Strict=new(false,true);
    private static string Input(string name)=>File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"TestInputs",name+".sp"));
    private static string Libraries=>"using System;"+Input("Utf8").Replace("using System;","")+Input("AsciiPrefixCandidate").Replace("using System;","");
    private static Compilation Compile(string source,bool library=false)
    {
        SourceFile[] files=[new("Utf8.sp",Input("Utf8")),new("AsciiPrefixCandidate.sp",Input("AsciiPrefixCandidate")),new("probe.sp",source)];
        return library?Compilation.CreateLibrary(files):Compilation.Create(files);
    }
    private static Compilation Api()=>Compile("""
        using System;
        public static class Api{
            public static int Decode(ReadOnlySpan<byte> source,Span<char> destination,out int written,out int error)
                =>Sharpest.Text.UtfTranscoderAsciiCandidate.TryDecodeUtf8Into(source,destination,out written,out error)?1:0;
        }
        """,library:true);
    private static (char[] Output,int Error) Expected(byte[] input)
    {
        try{return(Strict.GetChars(input),-1);}catch(DecoderFallbackException e){return([],e.Index);}
    }
    private static IEnumerable<int> Capacities(int count)=>new[]{0,Math.Max(0,count-1),count,count+3}.Distinct();
    private static void Run(ConvertBuffer decode,byte[] input)
    {
        var (expected,error)=Expected(input);byte[] original=(byte[])input.Clone();
        var a=GCHandle.Alloc(input,GCHandleType.Pinned);
        try
        {
            foreach(int capacity in Capacities(expected.Length))
            {
                char[] output=Enumerable.Repeat((char)0xA55A,capacity+4).ToArray(),check=(char[])output.Clone();
                bool success=error<0&&capacity>=expected.Length;if(success)expected.CopyTo(check,2);
                var b=GCHandle.Alloc(output,GCHandleType.Pinned);
                try
                {
                    Assert.Equal(success?1:0,decode(a.AddrOfPinnedObject(),input.Length,b.AddrOfPinnedObject()+4,capacity,out int written,out int actualError));
                    Assert.Equal(success?expected.Length:0,written);Assert.Equal(error,actualError);
                    Assert.Equal(check,output);Assert.Equal(original,input);
                }
                finally{b.Free();}
            }
        }
        finally{a.Free();}
    }

    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Native_ascii_positions_all_high_bytes_and_full_unicode_match_strict_oracle(bool optimize)
    {
        var c=Api();Assert.True(c.Success,string.Join("\n",c.Diagnostics));using var directory=new TestDirectory();
        var build=await NativeBuild.BuildLibraryAsync(c,Path.Combine(directory.Path,"ascii.dll"),[new("decode","Api.Decode")],optimize);
        nint module=NativeLibrary.Load(build.LibraryPath);
        try
        {
            var decode=Marshal.GetDelegateForFunctionPointer<ConvertBuffer>(NativeLibrary.GetExport(module,"decode"));
            foreach(int length in Enumerable.Range(0,66).Concat(new[]{127,128,129,4095,4096,4097}))
            {
                byte[] prefix=Enumerable.Range(0,length).Select(i=>(byte)(i*31&127)).ToArray();
                foreach(string hex in new[]{"","C280","E4B8AD","F48FBFBF","80","C080","EDA080","F4908080","F09080C0"})
                    Run(decode,[..prefix,..Convert.FromHexString(hex)]);
                for(int lead=128;lead<256;lead++)Run(decode,[..prefix,(byte)lead,128,128,128,65]);
            }
            var scalars=new StringBuilder();
            for(int scalar=0;scalar<=0x110000;scalar++)
            {
                if(scalar<0x110000&&(scalar<0xD800||scalar>0xDFFF))scalars.Append(char.ConvertFromUtf32(scalar));
                if(scalars.Length>=256||scalar==0x110000)
                {
                    Run(decode,Strict.GetBytes(scalars.ToString()));scalars.Clear();
                }
            }
            foreach(object[] row in UtfTranscoderTests.DecodeCases())Run(decode,Convert.FromHexString((string)row[0]));
        }
        finally{NativeLibrary.Free(module);}
    }

    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Native_two_byte_domain_and_continuation_positions_match_strict_oracle(bool optimize)
    {
        var c=Api();Assert.True(c.Success,string.Join("\n",c.Diagnostics));using var directory=new TestDirectory();
        var build=await NativeBuild.BuildLibraryAsync(c,Path.Combine(directory.Path,"widths.dll"),[new("decode","Api.Decode")],optimize);
        nint module=NativeLibrary.Load(build.LibraryPath);
        try
        {
            var decode=Marshal.GetDelegateForFunctionPointer<ConvertBuffer>(NativeLibrary.GetExport(module,"decode"));
            for(int first=0;first<256;first++)for(int second=0;second<256;second++)
                Run(decode,[(byte)first,(byte)second]);
            byte[][] prefixes=[[],Enumerable.Repeat((byte)65,31).ToArray(),Strict.GetBytes("¢中😀"),Strict.GetBytes(new string('A',17)+"¢中😀")];
            foreach(string hex in new[]{"C280","DFBF","E0A080","E18080","ED9FBF","EFBFBF","F0908080","F1808080","F48FBFBF","F5808080"})
            {
                byte[] sequence=Convert.FromHexString(hex);
                foreach(byte[] prefix in prefixes)
                {
                    for(int length=0;length<=sequence.Length;length++)Run(decode,[..prefix,..sequence.Take(length)]);
                    for(int at=1;at<sequence.Length;at++)for(int value=0;value<256;value++)
                    {
                        byte[] changed=(byte[])sequence.Clone();changed[at]=(byte)value;
                        Run(decode,[..prefix,..changed,..Strict.GetBytes("A¢中😀")]);
                    }
                    foreach(string suffix in new[]{"80","C080","EDA080","F4908080","F09080"})
                        Run(decode,[..prefix,..sequence,..Convert.FromHexString(suffix)]);
                }
            }
        }
        finally{NativeLibrary.Free(module);}
    }

    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Native_readonly_input_and_guarded_destination_keep_failure_atomicity(bool optimize)
    {
        var c=Api();Assert.True(c.Success,string.Join("\n",c.Diagnostics));using var directory=new TestDirectory();
        var build=await NativeBuild.BuildLibraryAsync(c,Path.Combine(directory.Path,"ascii-guard.dll"),[new("decode","Api.Decode")],optimize);
        nint module=NativeLibrary.Load(build.LibraryPath);int page=Environment.SystemPageSize;
        nint source=VirtualAlloc(0,(nuint)(page*3),0x3000,0x04),target=VirtualAlloc(0,(nuint)(page*3),0x3000,0x04);
        Assert.NotEqual(0,source);Assert.NotEqual(0,target);
        try
        {
            foreach(nint memory in new[]{source,target}){Assert.True(VirtualProtect(memory,(nuint)page,0x01,out _));Assert.True(VirtualProtect(memory+page*2,(nuint)page,0x01,out _));}
            var decode=Marshal.GetDelegateForFunctionPointer<ConvertBuffer>(NativeLibrary.GetExport(module,"decode"));
            foreach(int length in Enumerable.Range(0,66).Concat(new[]{127,128,129,255,256,257,1023,1024,1025}))
            foreach(string middle in new[]{"","C2A2E4B8ADF09F9880"})
            foreach(string suffix in new[]{"","C280","E4B8AD","F48FBFBF","80","EDA080","F09080"})
            foreach(bool end in new[]{false,true})
            {
                byte[] input=[..Enumerable.Range(0,length).Select(i=>(byte)(i*31&127)),..Convert.FromHexString(middle),..Convert.FromHexString(suffix)];
                var (expected,error)=Expected(input);byte[] converted=expected.SelectMany(value=>BitConverter.GetBytes(value)).ToArray();
                nint data=source+page+(end?page-input.Length:0);
                Assert.True(VirtualProtect(source+page,(nuint)page,0x04,out _));Marshal.Copy(input,0,data,input.Length);
                Assert.True(VirtualProtect(source+page,(nuint)page,0x02,out _));
                foreach(int capacity in Capacities(expected.Length))
                {
                    byte[] check=Enumerable.Repeat((byte)0xA5,page).ToArray();Marshal.Copy(check,0,target+page,page);
                    int offset=end?page-capacity*2:0;bool success=error<0&&capacity>=expected.Length;
                    if(success)converted.CopyTo(check,offset);
                    Assert.Equal(success?1:0,decode(data,input.Length,target+page+offset,capacity,out int written,out int actualError));
                    Assert.Equal(success?expected.Length:0,written);Assert.Equal(error,actualError);
                    byte[] actual=new byte[page];Marshal.Copy(target+page,actual,0,page);Assert.Equal(check,actual);
                }
            }
            Assert.Equal(1,decode(source,0,target,0,out int w,out int e));Assert.Equal(0,w);Assert.Equal(-1,e);
        }
        finally{Assert.True(VirtualFree(target,0,0x8000));Assert.True(VirtualFree(source,0,0x8000));NativeLibrary.Free(module);}
    }

    [Theory]
    [InlineData(0)] [InlineData(15)] [InlineData(16)] [InlineData(17)]
    [InlineData(31)] [InlineData(32)] [InlineData(33)] [InlineData(65)]
    public void Stack_slices_validate_before_capacity_and_need_no_allocations(int prefix)
    {
        string source=$$"""
            using System;
            static class Program{public static int Main(){
                Span<byte> storage=stackalloc byte[{{prefix+6}}];storage.Fill((byte)255);
                Span<char> output=stackalloc char[{{prefix+6}}];output.Fill((char)42330);
                for(int i=0;i<{{prefix}};i++)storage[i+1]=(byte)(i*31&127);
                storage[{{prefix+1}}]=240;storage[{{prefix+2}}]=159;storage[{{prefix+3}}]=152;storage[{{prefix+4}}]=128;
                var input=storage.Slice(1,{{prefix+4}});var target=output.Slice(1,{{prefix+3}});
                int written,error;
                if(!Sharpest.Text.UtfTranscoderAsciiCandidate.TryDecodeUtf8Into(input,target,out written,out error)||written!={{prefix+2}}||error!=-1)return 1;
                for(int i=0;i<{{prefix}};i++)if(target[i]!=(char)(i*31&127))return 2;
                if(target[{{prefix}}]!=(char)55357||target[{{prefix+1}}]!=(char)56832||target[{{prefix+2}}]!=(char)42330)return 3;
                target.Fill((char)42330);
                if(Sharpest.Text.UtfTranscoderAsciiCandidate.TryDecodeUtf8Into(input,target.Slice(0,{{prefix+1}}),out written,out error)||written!=0||error!=-1)return 4;
                storage[{{prefix+4}}]=65;
                var invalid=storage.Slice(1,{{prefix+4}});
                if(Sharpest.Text.UtfTranscoderAsciiCandidate.TryDecodeUtf8Into(invalid,Span<char>.Empty,out written,out error)||written!=0||error!={{prefix}})return 5;
                if(Sharpest.Text.UtfTranscoderAsciiCandidate.TryDecodeUtf8Into(invalid,target,out written,out error)||written!=0||error!={{prefix}})return 6;
                for(int i=0;i<output.Length;i++)if(output[i]!=(char)42330)return 7;
                if(storage[0]!=255||storage[{{prefix+5}}]!=255)return 8;
                return 0;
            }
            }
            """;
        Assert.Equal(0,CSharpDifferentialTests.ExecuteCSharp(source,Libraries));
        var c=Compile(source);Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        var result=c.InterpretWithResources();Assert.Equal(0,result.ExitCode);Assert.Equal(0,result.AllocationCount);Assert.Equal(0,result.DropCount);
    }
    [Fact]
    public void Resource_cases_succeed_in_CSharp_and_HIR()
    {
        foreach(var test in ResourceTraces())
        {
            Assert.Equal(0,CSharpDifferentialTests.ExecuteCSharp(test.Source));
            var c=FrontendTests.Compile(test.Source);Assert.True(c.Success,string.Join("\n",c.Diagnostics));
            var result=c.InterpretWithResources();Assert.Equal(0,result.ExitCode);
            Assert.Equal(test.Events.Count(e=>e.StartsWith("a",StringComparison.Ordinal)),result.AllocationCount);
            Assert.Equal(result.AllocationCount,result.DropCount);
        }
    }

    internal static IEnumerable<(string Source,string[] Events)> ResourceTraces()
    {
        string Source(string body)=>Libraries+"static class Program{public static int Main(){"+body+"}}";
        yield return(Source("Span<byte> b=stackalloc byte[65];b.Fill((byte)65);Span<char> c=stackalloc char[66];int w,e;for(int i=0;i<3;i++)if(!Sharpest.Text.UtfTranscoderAsciiCandidate.TryDecodeUtf8Into(b,c,out w,out e)||w!=65||e!=-1)return 1;return 0;"),[]);
        yield return(Source("Span<byte> b=stackalloc byte[65];b.Fill((byte)65);b[64]=255;Span<char> c=stackalloc char[1];c[0]='x';int w,e;if(Sharpest.Text.UtfTranscoderAsciiCandidate.TryDecodeUtf8Into(b,c,out w,out e)||w!=0||e!=64||c[0]!='x')return 1;return 0;"),[]);
        yield return(Source("Span<byte> b=stackalloc byte[33];b.Fill((byte)65);Span<char> c=stackalloc char[32];c.Fill('x');int w,e;if(Sharpest.Text.UtfTranscoderAsciiCandidate.TryDecodeUtf8Into(b,c,out w,out e)||w!=0||e!=-1)return 1;for(int i=0;i<c.Length;i++)if(c[i]!='x')return 2;return 0;"),[]);
        yield return(Source("byte[] b=new byte[33];char[] c=new char[36];int w,e;if(!Sharpest.Text.UtfTranscoderAsciiCandidate.TryDecodeUtf8Into(b,c,out w,out e)||w!=33||e!=-1)return 1;return 0;"),["a1:33","a2:72","d2","d1"]);
        string mixed="Span<byte> b=stackalloc byte[]{194,162,228,184,173,240,159,152,128,65};Span<char> c=stackalloc char[7];c.Fill('x');int w,e;";
        yield return(Source(mixed+"for(int i=0;i<3;i++){if(!Sharpest.Text.UtfTranscoderAsciiCandidate.TryDecodeUtf8Into(b,c.Slice(1,5),out w,out e)||w!=5||e!=-1)return 1;if(c[0]!='x'||c[1]!=(char)162||c[2]!='中'||c[3]!=(char)55357||c[4]!=(char)56832||c[5]!='A'||c[6]!='x')return 2;}return 0;"),[]);
        yield return(Source(mixed+"if(Sharpest.Text.UtfTranscoderAsciiCandidate.TryDecodeUtf8Into(b,c.Slice(1,4),out w,out e)||w!=0||e!=-1)return 1;for(int i=0;i<c.Length;i++)if(c[i]!='x')return 2;return 0;"),[]);
        yield return(Source(mixed+"b[9]=255;if(Sharpest.Text.UtfTranscoderAsciiCandidate.TryDecodeUtf8Into(b,Span<char>.Empty,out w,out e)||w!=0||e!=9)return 1;if(Sharpest.Text.UtfTranscoderAsciiCandidate.TryDecodeUtf8Into(b,c,out w,out e)||w!=0||e!=9)return 2;for(int i=0;i<c.Length;i++)if(c[i]!='x')return 3;return 0;"),[]);
        yield return(Source("byte[] b={194,162,228,184,173,240,159,152,128,65};char[] c=new char[7];int w,e;if(!Sharpest.Text.UtfTranscoderAsciiCandidate.TryDecodeUtf8Into(b,c,out w,out e)||w!=5||e!=-1)return 1;if(c[0]!=(char)162||c[1]!='中'||c[2]!=(char)55357||c[3]!=(char)56832||c[4]!='A'||c[5]!=0||c[6]!=0)return 2;return 0;"),["a1:10","a2:14","d2","d1"]);
    }
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int ConvertBuffer(nint source,int length,nint destination,int capacity,out int written,out int error);
    [DllImport("kernel32",SetLastError=true)] private static extern nint VirtualAlloc(nint address,nuint size,uint type,uint protection);
    [DllImport("kernel32",SetLastError=true)] private static extern bool VirtualProtect(nint address,nuint size,uint protection,out uint old);
    [DllImport("kernel32",SetLastError=true)] private static extern bool VirtualFree(nint address,nuint size,uint type);
}

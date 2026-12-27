using System.Runtime.InteropServices;
using System.Text;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class UtfTranscodeEncodeCandidateTests
{
    private static readonly UTF8Encoding Strict=new(false,true);
    private static string Library=>File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"TestInputs","AsciiPrefixCandidate.sp"));
    private static Compilation Compile(string source,bool library=false)
    {
        SourceFile[] files=[new("AsciiPrefixCandidate.sp",Library),new("probe.sp",source)];
        return library?Compilation.CreateLibrary(files):Compilation.Create(files);
    }
    private static Compilation Api()=>Compile("""
        using System;
        public static class Api{
            public static int Encode(ReadOnlySpan<char> source,Span<byte> destination,out int written,out int error)
                =>Sharpest.Text.UtfTranscoderAsciiCandidate.TryEncodeUtf8Into(source,destination,out written,out error)?1:0;
        }
        """,library:true);
    private static (byte[] Output,int Error) Expected(char[] input)
    {
        try{return(Strict.GetBytes(input),-1);}catch(EncoderFallbackException e){return([],e.Index);}
    }
    private static IEnumerable<int> Capacities(int count)=>new[]{0,Math.Max(0,count-1),count,count+3}.Distinct();
    private static void Run(ConvertBuffer encode,char[] input)
    {
        var (expected,error)=Expected(input);char[] original=(char[])input.Clone();
        var a=GCHandle.Alloc(input,GCHandleType.Pinned);
        try
        {
            foreach(int capacity in Capacities(expected.Length))
            {
                byte[] output=Enumerable.Repeat((byte)0xA5,capacity+8).ToArray(),check=(byte[])output.Clone();
                bool success=error<0&&capacity>=expected.Length;if(success)expected.CopyTo(check,4);
                var b=GCHandle.Alloc(output,GCHandleType.Pinned);
                try
                {
                    Assert.Equal(success?1:0,encode(a.AddrOfPinnedObject(),input.Length,b.AddrOfPinnedObject()+4,capacity,out int written,out int actualError));
                    Assert.Equal(success?expected.Length:0,written);Assert.Equal(error,actualError);
                    Assert.Equal(check,output);Assert.Equal(original,input);
                }
                finally{b.Free();}
            }
        }
        finally{a.Free();}
    }

    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Native_every_utf16_unit_and_unicode_scalar_match_strict_oracle(bool optimize)
    {
        var c=Api();Assert.True(c.Success,string.Join("\n",c.Diagnostics));using var directory=new TestDirectory();
        var build=await NativeBuild.BuildLibraryAsync(c,Path.Combine(directory.Path,"encode.dll"),[new("encode","Api.Encode")],optimize);
        nint module=NativeLibrary.Load(build.LibraryPath);
        try
        {
            var encode=Marshal.GetDelegateForFunctionPointer<ConvertBuffer>(NativeLibrary.GetExport(module,"encode"));
            for(int unit=0;unit<=65535;unit++)Run(encode,[(char)unit]);
            var scalars=new StringBuilder();
            for(int scalar=0;scalar<=0x110000;scalar++)
            {
                if(scalar<0x110000&&(scalar<0xD800||scalar>0xDFFF))scalars.Append(char.ConvertFromUtf32(scalar));
                if(scalars.Length>=256||scalar==0x110000){Run(encode,scalars.ToString().ToCharArray());scalars.Clear();}
            }
            foreach(object[] row in UtfTranscoderTests.EncodeCases())
                Run(encode,((string)row[0]).Split(',',StringSplitOptions.RemoveEmptyEntries).Select(v=>(char)int.Parse(v)).ToArray());
        }
        finally{NativeLibrary.Free(module);}
    }

    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Native_surrogate_matrix_and_prefix_positions_preserve_first_error(bool optimize)
    {
        var c=Api();Assert.True(c.Success,string.Join("\n",c.Diagnostics));using var directory=new TestDirectory();
        var build=await NativeBuild.BuildLibraryAsync(c,Path.Combine(directory.Path,"pairs.dll"),[new("encode","Api.Encode")],optimize);
        nint module=NativeLibrary.Load(build.LibraryPath);
        try
        {
            var encode=Marshal.GetDelegateForFunctionPointer<ConvertBuffer>(NativeLibrary.GetExport(module,"encode"));
            int[] boundaries=[0,127,128,2047,2048,55295,55296,56319,56320,57343,57344,65535];
            for(int high=55296;high<=56319;high++)foreach(int second in boundaries)Run(encode,[(char)high,(char)second,'A']);
            for(int low=56320;low<=57343;low++)foreach(int first in boundaries)Run(encode,[(char)first,(char)low,'A']);
            foreach(int length in Enumerable.Range(0,34).Concat(new[]{63,64,65,127,128,129,4096}))
            foreach(string middle in new[]{"","¢中😀"})
            foreach(string tail in new[]{"","\u007f\u0080\u07ff\u0800\ud7ff\ue000\uffff","😀","\ud800","\udfff","\ud800A","\ud800\ud800","\udbff\udfff\udc00"})
                Run(encode,(new string('A',length)+middle+tail).ToCharArray());
        }
        finally{NativeLibrary.Free(module);}
    }

    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Native_readonly_and_guard_pages_bound_vector_reads_and_all_writes(bool optimize)
    {
        var c=Api();Assert.True(c.Success,string.Join("\n",c.Diagnostics));using var directory=new TestDirectory();
        var build=await NativeBuild.BuildLibraryAsync(c,Path.Combine(directory.Path,"guard.dll"),[new("encode","Api.Encode")],optimize);
        nint module=NativeLibrary.Load(build.LibraryPath);int page=Environment.SystemPageSize;
        nint source=VirtualAlloc(0,(nuint)(page*3),0x3000,0x04),target=VirtualAlloc(0,(nuint)(page*3),0x3000,0x04);
        Assert.NotEqual(0,source);Assert.NotEqual(0,target);
        try
        {
            foreach(nint memory in new[]{source,target}){Assert.True(VirtualProtect(memory,(nuint)page,0x01,out _));Assert.True(VirtualProtect(memory+page*2,(nuint)page,0x01,out _));}
            var encode=Marshal.GetDelegateForFunctionPointer<ConvertBuffer>(NativeLibrary.GetExport(module,"encode"));
            foreach(int length in Enumerable.Range(0,34).Concat(new[]{63,64,65,127,128,129}))
            foreach(string suffix in new[]{"","¢中😀","\ud800","\udfff","\ud800A","😀\udc00"})
            foreach(bool end in new[]{false,true})
            {
                char[] input=(new string('A',length)+suffix).ToCharArray();var (expected,error)=Expected(input);
                nint data=source+page+(end?page-input.Length*2:0);
                Assert.True(VirtualProtect(source+page,(nuint)page,0x04,out _));Marshal.Copy(input,0,data,input.Length);
                Assert.True(VirtualProtect(source+page,(nuint)page,0x02,out _));
                foreach(int capacity in Capacities(expected.Length))
                {
                    byte[] check=Enumerable.Repeat((byte)0xA5,page).ToArray();Marshal.Copy(check,0,target+page,page);
                    int offset=end?page-capacity:0;bool success=error<0&&capacity>=expected.Length;
                    if(success)expected.CopyTo(check,offset);
                    Assert.Equal(success?1:0,encode(data,input.Length,target+page+offset,capacity,out int written,out int actualError));
                    Assert.Equal(success?expected.Length:0,written);Assert.Equal(error,actualError);
                    byte[] actual=new byte[page];Marshal.Copy(target+page,actual,0,page);Assert.Equal(check,actual);
                }
            }
            Assert.Equal(1,encode(source,0,target,0,out int w,out int e));Assert.Equal(0,w);Assert.Equal(-1,e);
        }
        finally{Assert.True(VirtualFree(target,0,0x8000));Assert.True(VirtualFree(source,0,0x8000));NativeLibrary.Free(module);}
    }

    [Theory]
    [InlineData(0)] [InlineData(7)] [InlineData(8)] [InlineData(9)]
    [InlineData(15)] [InlineData(16)] [InlineData(17)] [InlineData(33)]
    public void Stack_slices_validate_before_capacity_and_allocate_nothing(int prefix)
    {
        string source=$$"""
            using System;
            static class Program{public static int Main(){
                Span<char> storage=stackalloc char[{{prefix+4}}];storage.Fill('x');
                Span<byte> output=stackalloc byte[{{prefix+7}}];output.Fill((byte)165);
                for(int i=0;i<{{prefix}};i++)storage[i+1]=(char)(i*31&127);
                storage[{{prefix+1}}]=(char)55357;storage[{{prefix+2}}]=(char)56832;
                var input=storage.Slice(1,{{prefix+2}});var target=output.Slice(1,{{prefix+5}});
                int w,e;
                if(!Sharpest.Text.UtfTranscoderAsciiCandidate.TryEncodeUtf8Into(input,target,out w,out e)||w!={{prefix+4}}||e!=-1)return 1;
                for(int i=0;i<{{prefix}};i++)if(target[i]!=(byte)(i*31&127))return 2;
                if(target[{{prefix}}]!=240||target[{{prefix+1}}]!=159||target[{{prefix+2}}]!=152||target[{{prefix+3}}]!=128||target[{{prefix+4}}]!=165)return 3;
                target.Fill((byte)165);
                if(Sharpest.Text.UtfTranscoderAsciiCandidate.TryEncodeUtf8Into(input,target.Slice(0,{{prefix+3}}),out w,out e)||w!=0||e!=-1)return 4;
                storage[{{prefix+2}}]='A';
                var invalid=storage.Slice(1,{{prefix+2}});
                if(Sharpest.Text.UtfTranscoderAsciiCandidate.TryEncodeUtf8Into(invalid,Span<byte>.Empty,out w,out e)||w!=0||e!={{prefix}})return 5;
                if(Sharpest.Text.UtfTranscoderAsciiCandidate.TryEncodeUtf8Into(invalid,target,out w,out e)||w!=0||e!={{prefix}})return 6;
                for(int i=0;i<output.Length;i++)if(output[i]!=165)return 7;
                if(storage[0]!='x'||storage[{{prefix+3}}]!='x')return 8;
                return 0;
            }
            }
            """;
        Assert.Equal(0,CSharpDifferentialTests.ExecuteCSharp(source,Library));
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
            Assert.Equal(test.Events.Count(e=>e.StartsWith("a",StringComparison.Ordinal)),result.AllocationCount);Assert.Equal(result.AllocationCount,result.DropCount);
        }
    }
    internal static IEnumerable<(string Source,string[] Events)> ResourceTraces()
    {
        string Source(string body)=>Library+"static class Program{public static int Main(){"+body+"}}";
        string mixed="Span<char> s=stackalloc char[]{(char)162,'中',(char)55357,(char)56832,'A'};Span<byte> b=stackalloc byte[12];b.Fill((byte)165);int w,e;";
        yield return(Source(mixed+"for(int i=0;i<3;i++){if(!Sharpest.Text.UtfTranscoderAsciiCandidate.TryEncodeUtf8Into(s,b.Slice(1,10),out w,out e)||w!=10||e!=-1)return 1;if(b[0]!=165||b[1]!=194||b[2]!=162||b[3]!=228||b[4]!=184||b[5]!=173||b[6]!=240||b[7]!=159||b[8]!=152||b[9]!=128||b[10]!=65||b[11]!=165)return 2;}return 0;"),[]);
        yield return(Source(mixed+"if(Sharpest.Text.UtfTranscoderAsciiCandidate.TryEncodeUtf8Into(s,b.Slice(1,9),out w,out e)||w!=0||e!=-1)return 1;for(int i=0;i<b.Length;i++)if(b[i]!=165)return 2;return 0;"),[]);
        yield return(Source(mixed+"s[3]='A';if(Sharpest.Text.UtfTranscoderAsciiCandidate.TryEncodeUtf8Into(s,Span<byte>.Empty,out w,out e)||w!=0||e!=2)return 1;if(Sharpest.Text.UtfTranscoderAsciiCandidate.TryEncodeUtf8Into(s,b,out w,out e)||w!=0||e!=2)return 2;for(int i=0;i<b.Length;i++)if(b[i]!=165)return 3;return 0;"),[]);
        yield return(Source("char[] s=new char[33];byte[] b=new byte[36];int w,e;if(!Sharpest.Text.UtfTranscoderAsciiCandidate.TryEncodeUtf8Into(s,b,out w,out e)||w!=33||e!=-1)return 1;return 0;"),["a1:66","a2:36","d2","d1"]);
    }
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int ConvertBuffer(nint source,int length,nint destination,int capacity,out int written,out int error);
    [DllImport("kernel32",SetLastError=true)] private static extern nint VirtualAlloc(nint address,nuint size,uint type,uint protection);
    [DllImport("kernel32",SetLastError=true)] private static extern bool VirtualProtect(nint address,nuint size,uint protection,out uint old);
    [DllImport("kernel32",SetLastError=true)] private static extern bool VirtualFree(nint address,nuint size,uint type);
}

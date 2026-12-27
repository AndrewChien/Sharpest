using System.Runtime.InteropServices;
using System.Text;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class UtfTranscodeExportTests
{
    private static readonly UTF8Encoding Strict=new(false,true);
    private static Compilation Compile()=>UtfTranscoderTests.Compile(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"TestInputs","UtfTranscodeBufferApi.sp")),library:true);
    private static readonly NativeExport[] Exports=[new("decode","Sharpest.Text.Native.Api.Decode"),new("encode","Sharpest.Text.Native.Api.Encode")];
    private static (Array Output,int Error) Expected(Array source)
    {
        try{return(source is byte[] bytes?Strict.GetChars(bytes):Strict.GetBytes((char[])source),-1);}
        catch(DecoderFallbackException e){return(Array.Empty<char>(),e.Index);}
        catch(EncoderFallbackException e){return(Array.Empty<byte>(),e.Index);}
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Foreign_output_buffers_match_strict_oracle_and_keep_all_sentinels(bool optimize)
    {
        var c=Compile();Assert.True(c.Success,string.Join("\n",c.Diagnostics));using var directory=new TestDirectory();
        var build=await NativeBuild.BuildLibraryAsync(c,Path.Combine(directory.Path,"transcode.dll"),Exports,optimize);
        nint module=NativeLibrary.Load(build.LibraryPath);
        try
        {
            var decode=Marshal.GetDelegateForFunctionPointer<ConvertBuffer>(NativeLibrary.GetExport(module,"decode"));
            var encode=Marshal.GetDelegateForFunctionPointer<ConvertBuffer>(NativeLibrary.GetExport(module,"encode"));
            void Run(Array input)
            {
                var (expected,error)=Expected(input);bool decoding=input is byte[];int width=decoding?2:1;
                foreach(int capacity in new[]{0,Math.Max(0,expected.Length-1),expected.Length,expected.Length+3}.Distinct())
                {
                    Array output=decoding?Enumerable.Repeat((char)0xA55A,capacity+4).ToArray():Enumerable.Repeat((byte)0xA5,capacity+4).ToArray();
                    Array check=(Array)output.Clone(),original=(Array)input.Clone();bool success=error==-1&&capacity>=expected.Length;
                    if(success)Array.Copy(expected,0,check,2,expected.Length);
                    var a=GCHandle.Alloc(input,GCHandleType.Pinned);var b=GCHandle.Alloc(output,GCHandleType.Pinned);
                    try
                    {
                        int result=(decoding?decode:encode)(a.AddrOfPinnedObject(),input.Length,b.AddrOfPinnedObject()+2*width,capacity,out int written,out int actualError);
                        Assert.Equal(success?1:0,result);Assert.Equal(success?expected.Length:0,written);Assert.Equal(error,actualError);
                        Assert.Equal(check.Cast<object>(),output.Cast<object>());Assert.Equal(original.Cast<object>(),input.Cast<object>());
                    }
                    finally{b.Free();a.Free();}
                }
            }
            foreach(object[] row in UtfTranscoderTests.DecodeCases())Run(Convert.FromHexString((string)row[0]));
            foreach(object[] row in UtfTranscoderTests.EncodeCases())Run(((string)row[0]).Length==0?Array.Empty<char>():((string)row[0]).Split(',').Select(v=>(char)int.Parse(v)).ToArray());
            Assert.Equal(1,decode(0,0,0,0,out int w,out int e));Assert.Equal(0,w);Assert.Equal(-1,e);
            Assert.Equal(1,encode(0,0,0,0,out w,out e));Assert.Equal(0,w);Assert.Equal(-1,e);
        }
        finally{NativeLibrary.Free(module);}
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Foreign_transcoding_reads_readonly_pages_and_writes_only_guarded_capacity(bool optimize)
    {
        var c=Compile();using var directory=new TestDirectory();
        var build=await NativeBuild.BuildLibraryAsync(c,Path.Combine(directory.Path,"guard.dll"),Exports,optimize);
        nint module=NativeLibrary.Load(build.LibraryPath);int page=Environment.SystemPageSize;
        nint source=VirtualAlloc(0,(nuint)(page*3),0x3000,0x04),target=VirtualAlloc(0,(nuint)(page*3),0x3000,0x04);
        Assert.NotEqual(0,source);Assert.NotEqual(0,target);
        try
        {
            foreach(nint memory in new[]{source,target}){Assert.True(VirtualProtect(memory,(nuint)page,0x01,out _));Assert.True(VirtualProtect(memory+page*2,(nuint)page,0x01,out _));}
            var decode=Marshal.GetDelegateForFunctionPointer<ConvertBuffer>(NativeLibrary.GetExport(module,"decode"));
            var encode=Marshal.GetDelegateForFunctionPointer<ConvertBuffer>(NativeLibrary.GetExport(module,"encode"));
            foreach(bool decoding in new[]{false,true})foreach(int length in new[]{0,1,7,15,16,17,31,32,33,127,128,129})foreach(bool end in new[]{false,true})
            {
                byte[] input=decoding?Enumerable.Repeat((byte)65,length).ToArray():Enumerable.Range(0,length).SelectMany(_=>BitConverter.GetBytes((ushort)0x4E2D)).ToArray();
                int inputWidth=decoding?1:2,outputWidth=decoding?2:1,outputLength=decoding?length:length*3;
                nint data=source+page+(end?page-input.Length:0);
                Assert.True(VirtualProtect(source+page,(nuint)page,0x04,out _));Marshal.Copy(input,0,data,input.Length);
                Assert.True(VirtualProtect(source+page,(nuint)page,0x02,out _));
                byte[] converted=decoding?Strict.GetChars(input).SelectMany(value=>BitConverter.GetBytes(value)).ToArray():Strict.GetBytes(Enumerable.Repeat('中',length).ToArray());
                foreach(int capacity in new[]{0,Math.Max(0,outputLength-1),outputLength,outputLength+2}.Distinct())
                {
                    byte[] expected=Enumerable.Repeat((byte)0xA5,page).ToArray();Marshal.Copy(expected,0,target+page,page);
                    int offset=end?page-capacity*outputWidth:0;nint output=target+page+offset;
                    bool success=capacity>=outputLength;if(success)converted.CopyTo(expected,offset);
                    Assert.Equal(success?1:0,(decoding?decode:encode)(data,input.Length/inputWidth,output,capacity,out int written,out int error));
                    Assert.Equal(success?outputLength:0,written);Assert.Equal(-1,error);
                    byte[] actual=new byte[page];Marshal.Copy(target+page,actual,0,page);Assert.Equal(expected,actual);
                }
            }
        }
        finally{Assert.True(VirtualFree(target,0,0x8000));Assert.True(VirtualFree(source,0,0x8000));NativeLibrary.Free(module);}
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int ConvertBuffer(nint source,int sourceLength,nint destination,int destinationLength,out int written,out int error);
    [DllImport("kernel32",SetLastError=true)] private static extern nint VirtualAlloc(nint address,nuint size,uint type,uint protection);
    [DllImport("kernel32",SetLastError=true)] private static extern bool VirtualProtect(nint address,nuint size,uint protection,out uint oldProtection);
    [DllImport("kernel32",SetLastError=true)] private static extern bool VirtualFree(nint address,nuint size,uint type);
}

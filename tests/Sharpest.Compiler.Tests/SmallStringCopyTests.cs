using System.Runtime.InteropServices;
using Sharpest.MemoryPrimitives;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class SmallStringCopyTests
{
    internal const string Source="""
        public static class CopyKernels {
          static string Make(int length) {
            byte[] bytes=new byte[length];
            for(int i=0;i<length;i++) bytes[i]=(byte)(i%90+32);
            return string.FromUtf8(bytes).Unwrap();
          }
          static int Hash(in string text) {
            int hash=17;
            foreach(byte b in text.AsBytes()) hash=(hash*16777619)^b;
            return (hash^text.ByteLength)&2147483647;
          }
          public static int Append(int length,int rounds) {
            string text="prefix",suffix=Make(length);
            for(int i=0;i<rounds;i++) text+=suffix;
            return Hash(text);
          }
          public static int Self(int length,int rounds) {
            string text=Make(length);
            for(int i=0;i<rounds;i++) text+=text;
            return Hash(text);
          }
        }
        """;
    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Copies_preserve_entire_buffers_at_guard_pages_and_adjacent_ranges(bool optimize)
    {
        using var directory=new TestDirectory();
        string path=await SmallCopyProbe.BuildAsync(Path.Combine(directory.Path,"copy.dll"),optimize);
        var report=SmallCopyProbe.Run(path);
        Assert.Equal(23040,report.Rows.Count);Assert.Equal(1,report.NullZeroLengthCalls);
    }
    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Append_width_boundaries_preserve_content_through_reuse_and_growth(bool optimize)
    {
        var compilation=Compiler.Compilation.CreateLibrary(new SourceFile("copy.sp",Source));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildLibraryAsync(compilation,Path.Combine(directory.Path,"source.dll"),
            [new("append","CopyKernels.Append"),new("self","CopyKernels.Self")],optimize);
        nint module=NativeLibrary.Load(build.LibraryPath);
        try
        {
            foreach(string name in new[]{"append","self"})
            {
                var run=Marshal.GetDelegateForFunctionPointer<Run>(NativeLibrary.GetExport(module,name));
                foreach(int length in Enumerable.Range(0,66).Concat(new[]{95,96,97,127,128,129,255,256,257}))
                foreach(int rounds in new[]{0,1,2,3,7})
                {
                    byte[] piece=Enumerable.Range(0,length).Select(i=>(byte)(i%90+32)).ToArray();
                    var expected=new List<byte>(name=="append" ? "prefix"u8.ToArray() : []);
                    for(int i=0;i<(name=="self" ? 1<<rounds : rounds);i++) expected.AddRange(piece);
                    int hash=17;foreach(byte b in expected) hash=unchecked(hash*16777619)^b;
                    Assert.Equal((hash^expected.Count)&int.MaxValue,run(length,rounds));
                }
            }
        }
        finally { NativeLibrary.Free(module); }
    }
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Run(int length,int rounds);
}

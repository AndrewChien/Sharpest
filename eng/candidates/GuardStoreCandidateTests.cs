using System.Runtime.InteropServices;
using Xunit;

namespace Sharpest.Compiler.Tests;

// Copied into the isolated candidate gate; not part of the production project.
public sealed class GuardStoreCandidateTests
{
    [WindowsTheory]
    [InlineData(false, false, false)] [InlineData(false, false, true)]
    [InlineData(false, true, false)] [InlineData(false, true, true)]
    [InlineData(true, false, false)] [InlineData(true, false, true)]
    [InlineData(true, true, false)] [InlineData(true, true, true)]
    public async Task Composed_pipeline_keeps_scalar_batch_effects_and_varying_empty_owners(bool optimize, bool varying, bool effects)
    {
        var source = """
            using System;
            using System.Runtime.CompilerServices;
            public static class Api {
                [MethodImpl(MethodImplOptions.NoInlining)]
                static char Read(ReadOnlySpan<char> values,int index,ref int reads) { EFFECT return values[index]; }
                static int Fold(int length,int seed,ref int reads) {
                    char[] values=new char[length];
                    for(int i=0;i<length;i++)values[i]=(char)(seed+i*31);
                    ReadOnlySpan<char> view=values;int result=length;
                    for(int i=0;i<view.Length;i++)result=(result*31)^Read(view,i,ref reads);
                    return result;
                }
                public static int Single(int length,int seed) {
                    int reads=0;int result=Fold(length,seed,ref reads);return result+reads*97;
                }
                public static int Run(int length,int seed,Span<int> output) {
                    int reads=0;
                    for(int i=0;i<output.Length;i++)output[i]=Fold(WIDTH,seed+i,ref reads);
                    return reads;
                }
            }
            """.Replace("EFFECT", effects ? "reads++;" : "").Replace("WIDTH", varying ? "(length+i)&7" : "length");
        var compilation=Compilation.CreateLibrary(new SourceFile("guard-store.sp",source));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildLibraryAsync(compilation,Path.Combine(directory.Path,"composed.dll"),
            [new("single","Api.Single"),new("run","Api.Run")],optimize);
        var module=NativeLibrary.Load(build.LibraryPath);
        try
        {
            var single=Marshal.GetDelegateForFunctionPointer<Scalar>(NativeLibrary.GetExport(module,"single"));
            var run=Marshal.GetDelegateForFunctionPointer<Batch>(NativeLibrary.GetExport(module,"run"));
            foreach(var length in new[]{0,1,7,17,257})
            foreach(var seed in new[]{int.MinValue,-17,0,7,int.MaxValue})
            {
                Assert.Equal(unchecked(Fold(length,seed)+(effects?length*97:0)),single(length,seed));
                foreach(var count in new[]{0,1,7,17,257})
                {
                    var values=Enumerable.Repeat(0x5A5A5A5A,count+8).ToArray();
                    var expected=(int[])values.Clone();int reads=0;
                    for(var i=0;i<count;i++)
                    {
                        var width=varying?(length+i)&7:length;
                        expected[i+4]=Fold(width,unchecked(seed+i));
                        if(effects)reads+=width;
                    }
                    var pin=GCHandle.Alloc(values,GCHandleType.Pinned);
                    try { Assert.Equal(reads,run(length,seed,pin.AddrOfPinnedObject()+16,count)); }
                    finally { pin.Free(); }
                    Assert.Equal(expected,values);
                }
            }
            Assert.Equal(0,run(-1,0,0,0));
        }
        finally { NativeLibrary.Free(module); }
    }

    private static int Fold(int length,int seed)
    {
        var result=length;
        for(var i=0;i<length;i++)result=unchecked((result*31)^((seed+i*31)&65535));
        return result;
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Scalar(int length,int seed);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Batch(int length,int seed,nint output,int count);
}

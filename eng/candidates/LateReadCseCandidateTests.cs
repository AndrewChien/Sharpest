using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Xunit;

namespace Sharpest.Compiler.Tests;

// Copied into an isolated checkout; not part of the production test project.
public sealed class LateReadCseCandidateTests
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Kernel(int count, int seed);

    private const string Source = """
        using System.Runtime.CompilerServices;
        public class Leaf { public int Value; }
        public struct Entry { public Leaf Left; public Leaf Right; public int Tag; }
        public static class Api {
            [MethodImpl(MethodImplOptions.NoInlining)]
            static int Read(in Entry[] values,int depth) {
                if(depth<=0) {
                    int sum=0;
                    for(int i=0;i<values.Length;i++)
                        sum=(sum+values[i].Left.Value+3*values[i].Right.Value+values[i].Tag)&65535;
                    return sum;
                }
                return (3*Read(in values,depth-1)+5*Read(in values,depth-1)+depth)&65535;
            }
            public static int Run(int count,int seed) {
                Entry[] values=new Entry[]{new(){Left=new(){Value=seed&65535},Right=new(){Value=(seed+1)&65535},Tag=(seed+2)&65535}};
                if(count<=0) { Entry[] empty=new Entry[0]; return Read(in empty,3); }
                return Read(in values,3);
            }
        }
        """;

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Recursive_reads_match_the_oracle_and_only_release_merges_the_duplicate(bool optimize)
    {
        var compilation=Compilation.CreateLibrary(new SourceFile("recursive-read.sp",Source));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildLibraryAsync(compilation,Path.Combine(directory.Path,"read.dll"),
            [new("run","Api.Run")],optimize);
        var id=compilation.Lir!.Functions.Single(f=>f.Symbol.Name=="Read").Symbol.Id;
        var ir=File.ReadAllText(Path.ChangeExtension(build.LibraryPath,".codegen.ll"));
        var body=Regex.Match(ir,@"(?ms)^define[^\n]*@s"+id+@"\([^\n]*\n.*?^\}").Value;
        Assert.NotEmpty(body);
        Assert.Equal(optimize?1:2,Regex.Matches(body,@"call[^\n]*@s"+id+@"\(").Count);
        var module=NativeLibrary.Load(build.LibraryPath);
        try
        {
            var run=Marshal.GetDelegateForFunctionPointer<Kernel>(NativeLibrary.GetExport(module,"run"));
            foreach(var count in new[]{int.MinValue,-1,0,1,int.MaxValue})
            foreach(var seed in new[]{int.MinValue,-65537,-17,-1,0,1,7,65535,int.MaxValue})
            {
                long n=seed&65535;
                var sum=count<=0?0:n+3*((n+1)&65535)+((n+2)&65535);
                Assert.Equal((int)((512*sum+83)&65535),run(count,seed));
            }
        }
        finally { NativeLibrary.Free(module); }
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Repeated_calls_preserve_mutation_intervening_writes_and_distinct_sources(bool optimize)
    {
        var compilation=FrontendTests.Compile("""
            using System.Runtime.CompilerServices;
            public static class Program {
                [MethodImpl(MethodImplOptions.NoInlining)]
                static int Step(ref int value) { value+=1; return value; }
                [MethodImpl(MethodImplOptions.NoInlining)]
                static int Read(in int value) => value;
                public static int Main() {
                    int x=1;
                    int first=Step(ref x),second=Step(ref x);
                    int before=Read(in x);
                    x=11;
                    int after=Read(in x),other=7;
                    int different=Read(in other);
                    return first==2 && second==3 && before==3 && after==11 && different==7 ? 0 : 1;
                }
            }
            """);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Equal(0,compilation.Interpret());
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,"effects.exe"),optimize);
        Assert.Equal(0,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Untaken_reads_do_not_speculate_a_bounds_panic_and_taken_reads_still_panic(bool optimize)
    {
        foreach(var take in new[]{false,true})
        {
            var source="""
                using System.Runtime.CompilerServices;
                public static class Program {
                    [MethodImpl(MethodImplOptions.NoInlining)]
                    static int Read(in int[] values,int index) => values[index];
                    static int Test(in int[] values,bool take) {
                        if(take) return Read(in values,0)+Read(in values,0);
                        return 0;
                    }
                    public static int Main() { int[] values=new int[0]; return Test(in values,TAKE); }
                }
                """.Replace("TAKE",take?"true":"false");
            var compilation=FrontendTests.Compile(source);
            Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
            using var directory=new TestDirectory();
            var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,"bounds.exe"),optimize);
            Assert.Equal(take?70:0,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
        }
    }
}

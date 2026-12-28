using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Xunit;

namespace Sharpest.Compiler.Tests;

[Collection("LLVM pass environment")]
public sealed class LateDropCleanupTests
{
    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public void Cleanup_preserves_unrelated_functions_and_optimization_attributes(bool optimize)
    {
        var c=Compilation.CreateLibrary(new SourceFile("cleanup.sp",Source(false)));
        Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        var input=c.EmitLibraryLlvm([new("run","Api.Run")])+"""

            define i32 @keep_normal(i32 %n) {
              %x = mul i32 %n, 17
              ret i32 %x
            }
            define i32 @keep_always(i32 %n) alwaysinline {
              %x = add i32 %n, 7
              ret i32 %x
            }
            define i32 @keep_noinline(i32 %n) noinline {
              %x = xor i32 %n, 3
              ret i32 %x
            }
            define i32 @keep_optnone(i32 %n) noinline optnone {
              %x = add i32 %n, 0
              ret i32 %x
            }
            """;
        using var directory=new TestDirectory();
        var before=Functions(Emit(input,directory.Path,"before",optimize,"default<O2>"));
        var after=Functions(Emit(input,directory.Path,"after",optimize,null));
        foreach(var name in new[]{"keep_normal","keep_always","keep_noinline","keep_optnone"})Assert.Equal(before[name],after[name]);
        Assert.Contains("alwaysinline",after["keep_always"]);Assert.DoesNotContain("optnone",after["keep_always"]);
        Assert.Contains("noinline",after["keep_noinline"]);Assert.DoesNotContain("optnone",after["keep_noinline"]);
        Assert.Contains("noinline optnone",after["keep_optnone"]);
        if(optimize)Assert.DoesNotMatch(@"call (?:fastcc )?void @sharpest_drop\(",after["sharpest_export_run"]);
        else Assert.Equal(before,after);
    }

    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public void Modules_without_nullable_release_keep_the_original_pipeline(bool optimize)
    {
        var c=Compilation.CreateLibrary(new SourceFile("plain.sp","public static class Api{public static int Run(int n)=>n*17+3;}"));
        Assert.True(c.Success);var input=c.EmitLibraryLlvm([new("run","Api.Run")]);
        using var directory=new TestDirectory();
        var before=Emit(input,directory.Path,"before",optimize,"default<O2>");
        Assert.Equal(before,Emit(input,directory.Path,"after",optimize,null));
        Assert.Equal(File.ReadAllBytes(Path.Combine(directory.Path,"before.obj")),File.ReadAllBytes(Path.Combine(directory.Path,"after.obj")));
    }

    [WindowsTheory]
    [InlineData(false,false)] [InlineData(false,true)] [InlineData(true,false)] [InlineData(true,true)]
    public async Task Empty_nonempty_and_effectful_batches_keep_all_values_and_owned_cleanup(bool optimize,bool effects)
    {
        var source=Source(effects);var c=Compilation.CreateLibrary(new SourceFile("cleanup.sp",source));
        Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildLibraryAsync(c,Path.Combine(directory.Path,"cleanup.dll"),[new("run","Api.Run")],optimize);
        var module=NativeLibrary.Load(build.LibraryPath);
        try
        {
            var run=Marshal.GetDelegateForFunctionPointer<Kernel>(NativeLibrary.GetExport(module,"run"));
            foreach(var width in new[]{int.MinValue,-1,0,1,2,7,32,33,int.MaxValue})
            foreach(var rounds in new[]{-1,0,1,4,7})
            foreach(var seed in new[]{int.MinValue,-17,0,7,int.MaxValue})
            {
                var want=Expected(width,rounds,seed,effects);
                Assert.Equal(want,run(width,rounds,seed));
            }
        }
        finally { NativeLibrary.Free(module); }
    }

    private static int Expected(int width,int rounds,int seed,bool effects)
    {
        width=Math.Clamp(width,0,32);rounds=Math.Clamp(rounds,0,4);int checksum=seed,calls=0;
        for(int r=0;r<rounds;r++)
        {
            if(effects)calls++;
            for(int i=0;i<width;i++)checksum=unchecked(checksum*31+((r*13+i*17+seed)&65535));
        }
        return unchecked(checksum+calls*97);
    }

    internal static IEnumerable<(string Source,string[] Events)> ResourceTraces()
    {
        foreach(var width in new[]{0,2})
        {
            var source=Source(true)+$"\npublic static class Program{{public static int Main(){{Api.Run({width},2,7);return 7;}}}}";
            yield return(source,width==0?[]:["a1:16","a2:4","a3:4","d2","d3","d1","a4:16","a5:4","a6:4","d5","d6","d4"]);
        }
    }

    private static string Source(bool effects)=>"""
        using System.Collections.Generic;
        using System.Runtime.CompilerServices;
        class Leaf { public int Value; }
        public static class Api {
            [MethodImpl(MethodImplOptions.NoInlining)] static Leaf Make(int value)=>new(){Value=value};
            [MethodImpl(MethodImplOptions.NoInlining)] static void Touch(ref int calls){calls++;}
            public static int Run(int width,int rounds,int seed){
                width=width<0?0:width>32?32:width;rounds=rounds<0?0:rounds>4?4:rounds;
                int checksum=seed;int calls=0;
                for(int r=0;r<rounds;r++){
                    EFFECT
                    List<Leaf> values=new(width);
                    for(int i=0;i<width;i++)values.Add(Make((r*13+i*17+seed)&65535));
                    foreach(var value in values)checksum=checksum*31+value.Value;
                }
                return checksum+calls*97;
            }
        }
        """.Replace("EFFECT",effects?"Touch(ref calls);":"");

    private static string Emit(string input,string directory,string name,bool optimize,string? passes)
    {
        var previous=Environment.GetEnvironmentVariable("SHARPEST_LLVM_PASSES");
        try
        {
            Environment.SetEnvironmentVariable("SHARPEST_LLVM_PASSES",passes);
            var ir=Path.Combine(directory,name+".ll");NativeLlvm.EmitObject(input,Path.Combine(directory,name+".obj"),optimize,codegenIrPath:ir);
            return File.ReadAllText(ir);
        }
        finally { Environment.SetEnvironmentVariable("SHARPEST_LLVM_PASSES",previous); }
    }

    private static Dictionary<string,string> Functions(string ir)
    {
        var attributes=Regex.Matches(ir,@"^attributes #(?<id>\d+) = (?<value>.+)$",RegexOptions.Multiline)
            .ToDictionary(m=>m.Groups["id"].Value,m=>m.Groups["value"].Value);
        return Regex.Matches(ir,@"^define [^\n]*?@(?<name>[^ (]+)\(.*?^\}",RegexOptions.Multiline|RegexOptions.Singleline)
            .ToDictionary(m=>m.Groups["name"].Value,m=>Regex.Replace(m.Value,@"#(\d+)",a=>attributes[a.Groups[1].Value]));
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Kernel(int width,int rounds,int seed);
}

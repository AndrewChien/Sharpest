using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class StructBufferInitializationTests
{
    private const string Declarations="""
        using System;
        public enum Mark:byte { Zero=0, One=1 }
        public struct Pair { public byte Tag; public bool Flag; public int X; }
        public struct Nested { public byte Head; public Pair P; public char Tail; }
        public struct Three { public byte A; public byte B; public byte C; }
        public struct Empty { }
        public struct Maybe { public bool? Flag; public int X; }
        public struct Built { public byte Tag; public int X; public Built(int x) { Tag=11; X=x; } }
        public static class Program {
        static int Next(int x)=>x+3;
        static Pair Make(int x)=>new(){X=x};
        """;
    private sealed record Case(string Name,string Type,string Before,string After,string Loop,string Tail,string Check,bool Proven,int Extra=0,bool HeapOnly=false);
    private static IEnumerable<Case> Definitions()
    {
        const string prefix="for(int j=0;j<n;j++)";
        yield return new("fields","Pair","","","for(int i=0;i<n;i++)s[i]=new(){Tag=(byte)(seed+i),Flag=(i&1)!=0,X=seed+i*17};","",prefix+"if(s[j].Tag!=(byte)(seed+j)||s[j].Flag!=((j&1)!=0)||s[j].X!=seed+j*17)return 1;",true);
        yield return new("default-fields","Pair","","","for(int i=0;i<n;i++)s[i]=new(){X=seed+i};","",prefix+"if(s[j].Tag!=0||s[j].Flag||s[j].X!=seed+j)return 1;",true);
        yield return new("nested","Nested","","","for(int i=0;i<n;i++)s[i]=new(){Head=(byte)i,P=new(){X=seed+i},Tail=(char)(seed+i)};","",prefix+"if(s[j].Head!=(byte)j||s[j].P.Tag!=0||s[j].P.Flag||s[j].P.X!=seed+j||s[j].Tail!=(char)(seed+j))return 1;",true);
        yield return new("three-byte","Three","","","for(int i=0;i<n;i++)s[i]=new(){A=(byte)i,B=(byte)seed};","",prefix+"if(s[j].A!=(byte)j||s[j].B!=(byte)seed||s[j].C!=0)return 1;",true);
        yield return new("enum","Mark","","","for(int i=0;i<n;i++)s[i]=(Mark)(byte)(seed+i);","",prefix+"if((int)s[j]!=(int)(byte)(seed+j))return 1;",true);
        yield return new("default-value","Pair","","","for(int i=0;i<n;i++)s[i]=default(Pair);","",prefix+"if(s[j].Tag!=0||s[j].Flag||s[j].X!=0)return 1;",true);
        yield return new("snapshot","Pair","Pair value=new(){Tag=7,Flag=true,X=seed};","","for(int i=0;i<n;i++)s[i]=value;","",prefix+"if(s[j].Tag!=7||!s[j].Flag||s[j].X!=seed)return 1;",true);
        yield return new("field-snapshot","Pair","Nested value=new(){P=new(){X=seed}};","","for(int i=0;i<n;i++)s[i]=value.P;","",prefix+"if(s[j].Tag!=0||s[j].Flag||s[j].X!=seed)return 1;",true);
        yield return new("suffix","Pair","","","for(int i=0;i<n;i++)s[i]=new(){X=seed+i};","s[n]=new(){X=7};s[n+1]=default(Pair);",prefix+"if(s[j].X!=seed+j||s[j].Tag!=0||s[j].Flag)return 1; if(s[n].X!=7||s[n].Tag!=0||s[n].Flag||s[n+1].X!=0||s[n+1].Tag!=0||s[n+1].Flag)return 2;",true,2);
        yield return new("empty","Empty","","","for(int i=0;i<n;i++)s[i]=new();","","if(s.Length!=n)return 1;",true);
        yield return new("read-before","Pair","","int old=n==0?0:s[0].X;","for(int i=0;i<n;i++)s[i]=new(){X=seed+i};","","if(old!=0)return 1;"+prefix+"if(s[j].X!=seed+j)return 2;",false);
        yield return new("self-read","Pair","","","for(int i=0;i<n;i++)s[i]=new(){X=s[i].X+seed+i};","",prefix+"if(s[j].X!=seed+j||s[j].Tag!=0||s[j].Flag)return 1;",false);
        yield return new("partial","Pair","","","for(int i=0;i<n-1;i++)s[i]=new(){X=seed+i};","",prefix+"if(s[j].X!=(j<n-1?seed+j:0)||s[j].Tag!=0||s[j].Flag)return 1;",false);
        yield return new("call","Pair","","","for(int i=0;i<n;i++)s[i]=Make(seed+i);","",prefix+"if(s[j].X!=seed+j||s[j].Tag!=0||s[j].Flag)return 1;",false);
        yield return new("field-call","Pair","","","for(int i=0;i<n;i++)s[i]=new(){X=Next(seed+i)-3};","",prefix+"if(s[j].X!=seed+j||s[j].Tag!=0||s[j].Flag)return 1;",false);
        yield return new("constructor","Built","","","for(int i=0;i<n;i++)s[i]=new(seed+i);","",prefix+"if(s[j].X!=seed+j||s[j].Tag!=11)return 1;",false);
        yield return new("conditional","Pair","","","if(n>=0){for(int i=0;i<n;i++)s[i]=new(){X=seed+i};}","",prefix+"if(s[j].X!=seed+j||s[j].Tag!=0||s[j].Flag)return 1;",false);
        yield return new("missing-suffix","Pair","","","for(int i=0;i<n;i++)s[i]=new(){X=seed+i};","",prefix+"if(s[j].X!=seed+j)return 1; if(s[n].X!=0||s[n].Tag!=0||s[n].Flag)return 2;",false,1);
        yield return new("nullable-field","Maybe","","","for(int i=0;i<n;i++)s[i]=new(){X=seed+i};","",prefix+"if(s[j].X!=seed+j||s[j].Flag.HasValue)return 1;",false,HeapOnly:true);
        yield return new("nullable-tail","Maybe","","","for(int i=0;i<n;i++)s[i]=new(){X=seed+i,Flag=true};","",prefix+"if(s[j].X!=seed+j||!s[j].Flag.Value)return 1; if(s[n].X!=0||s[n].Flag.HasValue)return 2;",false,1,true);
    }
    public static IEnumerable<object[]> Cases()
    {
        foreach(var c in Definitions())
        foreach(var stack in c.HeapOnly?new[]{false}:new[]{false,true})
        {
            var length=c.Extra==0?"n":$"n+{c.Extra}";
            var allocation=stack?$"Span<{c.Type}> s=stackalloc {c.Type}[{length}];":$"{c.Type}[] s=new {c.Type}[{length}];";
            var source=Declarations+$"public static int Run(int n,int seed){{{c.Before}{allocation}{c.After}{c.Loop}{c.Tail}{c.Check}return 0;}}public static int Main()=>Run(17,-37);}}";
            yield return [c.Name+(stack?"-stack":"-heap"),source,stack,c.Proven];
        }
    }
    [Theory]
    [MemberData(nameof(Cases))]
    public void Complete_values_and_resource_contract_are_preserved(string name,string source,bool stack,bool proven)
    {
        _=name;
        var compilation=FrontendTests.Compile(source);Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var result=compilation.InterpretWithResources();Assert.Equal(0,result.ExitCode);Assert.Equal(stack||name=="empty-heap"?0:1,result.AllocationCount);
        var instructions=compilation.Lir!.Functions.SelectMany(f=>f.Blocks).SelectMany(b=>b.Instructions);
        // The rejected candidate's positive cases remain value regressions;
        // unproven loops must continue to preserve their default initialization.
        if(!proven)Assert.False(stack?Assert.Single(instructions.OfType<LirStackAlloc>()).InitializationOverwritten:Assert.Single(instructions.OfType<LirNewArray>()).InitializationOverwritten);
        // A zero-initialized C# array is the reference for Sharpest's defined stack defaults.
        Assert.Equal(0,CSharpDifferentialTests.ExecuteCSharp(source.Replace("stackalloc ","new ")));
    }
    public static IEnumerable<object[]> Native()=>Cases().SelectMany(c=>new[]{c.Append(false).ToArray(),c.Append(true).ToArray()});
    [WindowsTheory]
    [MemberData(nameof(Native))]
    public async Task Native_full_values_match_the_reference(string name,string source,bool stack,bool proven,bool optimize)
    {
        _=name;_=stack;_=proven;
        await CheckNative(source,optimize,false);
    }
    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Poisoned_buffers_preserve_all_fields_and_defaults(bool optimize)
    {
        foreach(var c in Cases())await CheckNative((string)c[1],optimize,true);
    }
    public static IEnumerable<object[]> Panics()=>ArrayInitializationTests.Panics().SelectMany(c=>new[]{c.Append(false).ToArray(),c.Append(true).ToArray()});
    [WindowsTheory]
    [MemberData(nameof(Panics))]
    public async Task Invalid_lengths_suffixes_and_later_indices_still_panic(string body,bool optimize,bool stack)
    {
        var storage=stack?"Span<Pair> a=stackalloc Pair[":"Pair[] a=new Pair[";
        body=body.Replace("int[] a=new int[",storage).Replace("Sum(a)","a.Length").Replace("return a[n];","return a[n].X;");
        body=Regex.Replace(body,@"a\[([^\]]+)\]=(\d+);","a[$1]=new Pair(){X=$2};");
        var compilation=FrontendTests.Compile(Declarations+"public static int Main(){"+body+"}}");
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));Assert.Throws<SharpestPanicException>(()=>compilation.Interpret());
        using var directory=new TestDirectory();var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,"panic.exe"),optimize);
        Assert.Equal(70,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Kernel(int n,int seed);
    private static async Task CheckNative(string source,bool optimize,bool poison)
    {
        using var directory=new TestDirectory();var toolchain=NativeToolchain.Discover();
        var compilation=FrontendTests.Compile(source);Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var ir=compilation.EmitLibraryLlvm([new("run","Program.Run")]);
        if(poison)
        {
            ir=ArrayInitializationTests.Poison(ir);
            var stack=compilation.Lir!.Functions.SelectMany(f=>f.Blocks).SelectMany(b=>b.Instructions).OfType<LirStackAlloc>().SingleOrDefault();
            if(stack is not null)
            {
                var size=TargetLayout.Get(((ArrayTypeSymbol)stack.Target.Type).ElementType).Size;int matches=0;
                ir=Regex.Replace(ir,@"(?m)^  (%r\d+) = alloca [^,\r\n]+, i64 (%r\d+|\d+), align \d+\r?$",m=>
                {
                    int id=matches++;
                    return m.Value+$"\n  %poison_bytes{id} = mul i64 {m.Groups[2].Value}, {size}\n  call void @llvm.memset.p0.i64(ptr {m.Groups[1].Value}, i8 -91, i64 %poison_bytes{id}, i1 true)";
                });
                Assert.Equal(size==0?0:1,matches);
            }
        }
        var stem=Path.Combine(directory.Path,"buffer");NativeLlvm.EmitObject(ir,stem+".obj",optimize,compilation.Lir!.LayoutTypes);
        var link=await ProcessRunner.RunAsync(toolchain.LinkerPath,["/nologo","/machine:x64","/dll","/noentry","/nodefaultlib","/out:"+stem+".dll",stem+".obj",toolchain.Kernel32Path,toolchain.RuntimeLibraryPath!,Path.Combine(Path.GetDirectoryName(toolchain.RuntimeLibraryPath)!,"libvcruntime.lib"),"/export:run=sharpest_export_run"]);
        Assert.True(link.ExitCode==0,link.StandardOutput+link.StandardError);
        var module=NativeLibrary.Load(stem+".dll");
        try
        {
            var run=Marshal.GetDelegateForFunctionPointer<Kernel>(NativeLibrary.GetExport(module,"run"));
            foreach(var n in new[]{0,1,7,17,257})foreach(var seed in new[]{int.MinValue,-1,0,7,int.MaxValue})Assert.Equal(0,run(n,seed));
        }
        finally{NativeLibrary.Free(module);}
    }
}

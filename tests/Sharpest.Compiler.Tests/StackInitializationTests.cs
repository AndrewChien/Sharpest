using Xunit;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace Sharpest.Compiler.Tests;

public sealed class StackInitializationTests
{
    private static string Source(string body)=>"using System;public struct Pair{public byte Tag;public bool Flag;public int X;}public static class Program{static int Next(int value)=>value+3;public static int Main(){"+body+"}}";
    public static IEnumerable<object[]> Cases()
    {
        foreach(var type in new[]{"int","byte","char","bool"})
        {
            string value=type=="bool"?"(i&1)!=0":$"({type})(i*31+7)";
            string read=type=="bool"?"(s[i]?1:0)":"(int)s[i]";
            string expected=type=="bool"?"((i&1)!=0?1:0)":$"(int)({type})(i*31+7)";
            foreach(var form in new[]{"length","bound","suffix","rhs-step","condition-loop"})
            {
                string allocate=form=="suffix"?"n+2":"n";
                string bound=form=="length"?"s.Length":"n";
                string loop=form=="rhs-step"?(type=="int"?"for(int i=0;i<n;)s[i]=i++;":$"for(int i=0;i<n;)s[i]=({type})i++;"):$"for(int i=0;i<{bound};i++)s[i]={value};";
                if(form=="rhs-step"&&type=="bool")continue;
                if(form=="condition-loop")loop=$"if(n>=0){{for(int i=0;i<s.Length;i++)s[i]={value};}}";
                string zero=type=="bool"?"false":$"({type})0";
                string tail=form=="suffix"?$"s[n]={zero};s[n+1]={zero};":"";
                string check=form=="rhs-step"?$"(int)({type})i":expected;
                string body=$"for(int n=0;n<258;n++){{Span<{type}> s=stackalloc {type}[{allocate}];{loop}{tail}for(int i=0;i<n;i++)if({read}!={check})return 1;}}return 0;";
                // The conditional wrapper is deliberately outside the closed adjacent proof.
                yield return [type+"-"+form,Source(body),form!="condition-loop"&&(form!="rhs-step"||type=="int")];
            }
        }
        yield return ["initializer-scalars",Source("Span<int> s=stackalloc[]{Next(1),Next(2)};return s[0]==4&&s[1]==5?0:1;"),true];
        yield return ["initializer-struct",Source("Span<Pair> s=stackalloc Pair[]{new(){Tag=255,Flag=true,X=-7},new(){X=11}};return s[0].Tag==255&&s[0].Flag&&s[0].X==-7&&s[1].Tag==0&&!s[1].Flag&&s[1].X==11?0:1;"),true];
    }
    public static IEnumerable<object[]> Fallbacks()
    {
        yield return Case("read-default", "Span<int> s=stackalloc int[7];int x=s[6];for(int i=0;i<s.Length;i++)s[i]=i;return x;",0);
        yield return Case("self-read", "Span<int> s=stackalloc int[7];for(int i=0;i<s.Length;i++)s[i]=s[i]+i;return s[6];",6);
        yield return Case("partial", "Span<int> s=stackalloc int[7];for(int i=0;i<3;i++)s[i]=i+1;return s[6];",0);
        yield return Case("start-one", "Span<int> s=stackalloc int[7];for(int i=1;i<s.Length;i++)s[i]=i;return s[0];",0);
        yield return Case("step-two", "Span<int> s=stackalloc int[7];for(int i=0;i<s.Length;i+=2)s[i]=i;return s[1];",0);
        yield return Case("break", "Span<int> s=stackalloc int[7];for(int i=0;i<s.Length;i++){s[i]=i;if(i==2)break;}return s[6];",0);
        yield return Case("continue", "Span<int> s=stackalloc int[7];for(int i=0;i<s.Length;i++){if(i==2)continue;s[i]=i;}return s[2];",0);
        yield return Case("call-rhs", "Span<int> s=stackalloc int[7];for(int i=0;i<s.Length;i++)s[i]=Next(i);return s[6];",9);
        yield return Case("missing-tail", "int n=3;Span<int> s=stackalloc int[n+1];for(int i=0;i<n;i++)s[i]=i;return s[n];",0);
        yield return Case("conditional-write", "Span<bool> s=stackalloc bool[7];for(int i=0;i<s.Length;i++){if(i!=3)s[i]=true;}return s[3]?1:0;",0);
        yield return Case("readonly", "ReadOnlySpan<int> s=stackalloc int[7];return s[6];",0);
        yield return Case("struct-loop", "Span<Pair> s=stackalloc Pair[7];for(int i=0;i<s.Length;i++)s[i]=new(){Tag=7,Flag=true,X=i};return s[6].X;",6);
    }
    private static object[] Case(string name,string body,int expected)=>[name,Source(body),expected];

    [Theory]
    [MemberData(nameof(Cases))]
    public void Full_writes_have_the_expected_lir_decision_and_native_results(string name,string source,bool overwritten)
    {
        _=name;
        var compilation=FrontendTests.Compile(source);Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var result=compilation.InterpretWithResources(5_000_000);
        Assert.Equal(0,result.AllocationCount);Assert.Equal(0,result.ExitCode);
        Assert.Equal(overwritten,Assert.Single(compilation.Lir!.Functions.SelectMany(f=>f.Blocks).SelectMany(b=>b.Instructions).OfType<LirStackAlloc>()).InitializationOverwritten);
    }

    [Theory]
    [MemberData(nameof(Fallbacks))]
    public void Observable_defaults_and_unproven_loops_keep_initialization(string name,string source,int expected)
    {
        _=name;var compilation=FrontendTests.Compile(source);Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Equal(expected,compilation.Interpret());
        Assert.False(Assert.Single(compilation.Lir!.Functions.SelectMany(f=>f.Blocks).SelectMany(b=>b.Instructions).OfType<LirStackAlloc>()).InitializationOverwritten);
    }

    public static IEnumerable<object[]> Native()=>Cases().Select(c=>new object[]{c[0],c[1],0}).Concat(Fallbacks()).SelectMany(c=>new[]{c.Append(false).ToArray(),c.Append(true).ToArray()});
    [WindowsTheory]
    [MemberData(nameof(Native))]
    public async Task Original_result_is_preserved_in_native_code(string name,string source,int expected,bool optimize)
    {
        var compilation=FrontendTests.Compile(source);Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,name+".exe"),optimize);
        Assert.Equal(expected,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Run();

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Dirty_stack_bytes_cannot_replace_observable_defaults(bool optimize)
    {
        using var directory=new TestDirectory();
        var toolchain=NativeToolchain.Discover();
        foreach(var item in Cases().Select(c=>new object[]{c[0],c[1],0}).Concat(Fallbacks()))
        {
            var compilation=FrontendTests.Compile((string)item[1]);
            Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
            var stack=Assert.Single(compilation.Lir!.Functions.SelectMany(f=>f.Blocks).SelectMany(b=>b.Instructions).OfType<LirStackAlloc>());
            var size=TargetLayout.Get(((ArrayTypeSymbol)stack.Target.Type).ElementType).Size;
            var ir=compilation.EmitLibraryLlvm([new("run","Program.Main")]);
            int matches=0;
            ir=Regex.Replace(ir,@"(?m)^  (%r\d+) = alloca [^,\r\n]+, i64 (%r\d+|\d+), align \d+\r?$",match=>
            {
                int id=matches++;
                return match.Value+$"\n  %stack_poison_bytes{id} = mul i64 {match.Groups[2].Value}, {size}\n  call void @llvm.memset.p0.i64(ptr {match.Groups[1].Value}, i8 -91, i64 %stack_poison_bytes{id}, i1 true)";
            });
            Assert.Equal(1,matches);
            var stem=Path.Combine(directory.Path,(string)item[0]);
            NativeLlvm.EmitObject(ir,stem+".obj",optimize,compilation.Lir.LayoutTypes);
            var result=await ProcessRunner.RunAsync(toolchain.LinkerPath,["/nologo","/machine:x64","/dll","/noentry","/nodefaultlib","/out:"+stem+".dll",stem+".obj",toolchain.Kernel32Path,
                toolchain.RuntimeLibraryPath!,Path.Combine(Path.GetDirectoryName(toolchain.RuntimeLibraryPath)!,"libvcruntime.lib"),"/export:run=sharpest_export_run"]);
            Assert.True(result.ExitCode==0,result.StandardOutput+result.StandardError);
            var module=NativeLibrary.Load(stem+".dll");
            try{Assert.Equal((int)item[2],Marshal.GetDelegateForFunctionPointer<Run>(NativeLibrary.GetExport(module,"run"))());}
            finally{NativeLibrary.Free(module);}
        }
    }

    [WindowsTheory]
    [MemberData(nameof(ArrayInitializationTests.Panics),MemberType=typeof(ArrayInitializationTests))]
    public async Task Length_overflow_and_bounds_still_panic(string body,bool optimize)
    {
        var source=Source(body.Replace("int[] a=new int[","Span<int> a=stackalloc int[").Replace("Sum(a)","a.Length"));
        var compilation=FrontendTests.Compile(source);Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Throws<SharpestPanicException>(()=>compilation.Interpret());
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,"panic.exe"),optimize);
        Assert.Equal(70,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }
}

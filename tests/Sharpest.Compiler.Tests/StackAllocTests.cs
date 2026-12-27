using Microsoft.CodeAnalysis.CSharp;
using System.Runtime.InteropServices;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class StackAllocTests
{
    public static string Source(string body, string helpers = "") => """
        using System;
        public struct Pair { public byte Tag; public bool Flag; public int X; }
        public struct Nested { public Pair P; public char Code; }
        public struct Empty {}
        public enum Code:byte { One=1 }
        public class Leaf { public int X; }
        public struct Owner { public Leaf Value; }
        public readonly ref struct Row {
            public readonly ReadOnlySpan<int> Values;
            public Row(ReadOnlySpan<int> values){Values=values;}
        }
        public static class Program {
            static int Next(ref int calls){calls=calls*10+1;return 3;}
            static int Item(ref int calls){calls=calls*10+2;return calls;}
            static Span<int> Echo(Span<int> values)=>values;
            static ReadOnlySpan<int> Read(ReadOnlySpan<int> values)=>values;
            static ref int First(ref int value)=>ref value;
            static int Sum(ReadOnlySpan<int> values){int n=0;foreach(int x in values)n+=x;return n;}
            static bool Choose()=>true;
            static int Recursive(int n){Span<int> s=stackalloc int[]{n};return n==0?s[0]:s[0]+Recursive(n-1);}
            static T Generic<T>(T value) where T:unmanaged {Span<T> s=stackalloc T[3];s.Fill(value);return s[2];}
            static int Large(int n){Span<int> s=stackalloc int[n];s[0]=3;s[^1]=4;return s[0]+s[^1]+s[n/2];}
        """ + helpers + "public static int Main(){" + body + "}}";

    public static IEnumerable<object[]> Cases()
    {
        yield return Case("explicit-init", "Span<int> s=stackalloc int[3]{3,5,7};return Sum(s);", 15);
        yield return Case("constant-size", "Span<int> s=stackalloc int[1+2]{3,5,7};return Sum(s);", 15);
        yield return Case("omitted-size", "Span<int> s=stackalloc int[]{3,5,7};return s[^1]+s[0];", 10);
        yield return Case("inferred-init", "Span<int> s=stackalloc[]{3,5,7};return Sum(s);", 15);
        yield return Case("readonly", "ReadOnlySpan<int> s=stackalloc int[]{3,5};return Sum(s);", 8);
        yield return Case("readonly-inferred", "ReadOnlySpan<int> s=stackalloc[]{3,5};return s[1];", 5);
        yield return Case("empty-list", "Span<int> s=stackalloc int[]{};return s.Length;", 0);
        yield return Case("empty-count", "int calls=0;Span<int> s=stackalloc int[Next(ref calls)-3];s.Fill(7);return s.Length+calls;", 1);
        yield return Case("dynamic", "int calls=0;Span<int> s=stackalloc int[Next(ref calls)];s.Fill(7);return Sum(s)+calls;", 22);
        yield return Case("init-order", "int calls=0;Span<int> s=stackalloc int[]{Item(ref calls),Item(ref calls),Item(ref calls)};return s[0]==2&&s[1]==22&&s[2]==222&&calls==222?7:0;", 7);
        yield return Case("mutable-slice", "Span<int> s=stackalloc int[]{3,5,7};s[1..].Fill(9);return Sum(s);", 21);
        yield return Case("clear", "Span<int> s=stackalloc int[]{3,5};s.Clear();return Sum(s);", 0);
        yield return Case("copy-to", "Span<int> s=stackalloc int[]{3,5};Span<int> t=stackalloc int[2];s.CopyTo(t);return Sum(t);", 8);
        yield return Case("to-array", "Span<int> s=stackalloc int[]{3,5};int[] a=s.ToArray();s[0]=9;return a[0]+s[0];", 12, 1);
        yield return Case("ref-element", "Span<int> s=stackalloc int[]{3,5};ref int x=ref s[1];x+=7;return Sum(s);", 15);
        yield return Case("ref-return", "Span<int> s=stackalloc int[]{3,5};ref int x=ref First(ref s[0]);x=11;return Sum(s);", 16);
        yield return Case("readonly-ref", "ReadOnlySpan<int> s=stackalloc int[]{3,5};ref readonly int x=ref s[1];return x;", 5);
        yield return Case("borrow-call", "Span<int> s=stackalloc int[]{3,5};var t=Echo(s);t[0]=7;return Sum(s);", 12);
        yield return Case("direct-call", "return Sum(stackalloc int[]{3,5,7});", 15);
        yield return Case("direct-returned-call", "var s=Echo(stackalloc int[]{3,5});s.Fill(7);return Sum(s);", 14);
        yield return Case("ref-struct", "Row r=new Row(stackalloc int[]{3,5});return Sum(r.Values);", 8);
        yield return Case("conditional-true", "Span<int> s=Choose()?stackalloc int[]{3}:stackalloc int[]{5};s[0]+=7;return s[0];", 10);
        yield return Case("conditional-false", "Span<int> s=!Choose()?stackalloc int[]{3}:stackalloc int[]{5};return s[0];", 5);
        yield return Case("mixed-empty", "ReadOnlySpan<int> s=Choose()?stackalloc int[]{3}:ReadOnlySpan<int>.Empty;return Sum(s);", 3);
        yield return Case("branch", "if(Choose()){Span<int> s=stackalloc int[]{7};return s[0];}return 3;", 7);
        yield return Case("early-return", "if(Choose())return 7;Span<int> s=stackalloc int[]{3};return s[0];", 7);
        yield return Case("nested-loop-choice", "int total=0;for(int i=0;i<3;i++){Span<int> s=i==1?stackalloc int[]{3}:stackalloc int[]{5};total+=s[0];}return total;", 13);
        yield return Case("loop", "int total=0;for(int i=0;i<4;i++){Span<int> s=stackalloc int[]{i,3};total+=Sum(s);}return total;", 18);
        yield return Case("loop-continue-break", "int total=0;for(int i=0;i<5;i++){Span<int> s=stackalloc int[]{i};if(i==1)continue;total+=s[0];if(i==3)break;}return total;", 5);
        yield return Case("recursive", "return Recursive(7);", 28);
        yield return Case("byte", "Span<byte> s=stackalloc byte[]{0,128,255};return s[0]+s[1]+s[2];", 383);
        yield return Case("char", "Span<char> s=stackalloc char[]{'a',(char)65535};return s[1];", 65535);
        yield return Case("bool", "Span<bool> s=stackalloc bool[]{false,true};s[0]=s[1];return s[0]?7:0;", 7);
        yield return Case("enum", "Span<Code> s=stackalloc Code[]{Code.One,(Code)255};return (int)s[0]+(int)s[1];", 256);
        yield return Case("struct", "Span<Pair> s=stackalloc Pair[]{new(){Tag=3,Flag=true,X=7}};s[0].X+=5;return s[0].Tag+s[0].X+(s[0].Flag?1:0);", 16);
        yield return Case("nested", "Span<Nested> s=stackalloc Nested[2];s.Fill(new(){P=new(){Tag=3,Flag=true,X=7},Code='a'});return s[1].P.X+s[1].Code;", 104);
        yield return Case("zst", "Span<Empty> s=stackalloc Empty[7];s.Fill(new Empty());s.Clear();return s.Length;", 7);
        yield return Case("zst-init", "Span<Empty> s=stackalloc Empty[]{new(),new()};return s[1..].Length;", 1);
        yield return Case("generic", "return Generic(7);", 7);
        yield return Case("generic-struct", "Pair p=Generic(new Pair(){Tag=3,Flag=true,X=7});return p.Tag+p.X;", 10);
        yield return Case("generic-empty", "Empty e=Generic(new Empty());return 7;", 7);
    }

    private static object[] Case(string name,string body,int expected,int allocations=0)=>[name,Source(body),expected,allocations];
    public static IEnumerable<object[]> Native()=>Cases().Concat(SafeDefaults()).SelectMany(c=>new[]{c.Append(false).ToArray(),c.Append(true).ToArray()});

    [Theory]
    [MemberData(nameof(Cases))]
    public void Initialized_programs_match_csharp_and_resources(string name,string source,int expected,int allocations)
    {
        _=name;
        Assert.Equal(expected,CSharpDifferentialTests.ExecuteCSharp(source,languageVersion:LanguageVersion.CSharp13));
        CheckResources(source,expected,allocations);
    }

    public static IEnumerable<object[]> SafeDefaults()
    {
        yield return Case("default-int", "int calls=0;Span<int> s=stackalloc int[Next(ref calls)];return Sum(s)+calls;", 1);
        yield return Case("default-bool", "Span<bool> s=stackalloc bool[257];for(int i=0;i<s.Length;i++)if(s[i])return 1;return 0;", 0);
        yield return Case("default-nested", "Span<Nested> s=stackalloc Nested[3];return s[2].P.Tag+s[1].P.X+s[0].Code+(s[2].P.Flag?1:0);", 0);
        yield return Case("var-view", "var s=stackalloc int[]{3,5};s[0]+=7;return Sum(s);", 15);
        yield return Case("default-enum", "Span<Code> s=stackalloc Code[3];return (int)s[1];", 0);
        yield return Case("large-dynamic", "return Large(32769);", 7);
    }

    [Theory]
    [MemberData(nameof(SafeDefaults))]
    public void Safe_defaults_and_sharpest_inference_are_defined(string name,string source,int expected,int allocations)
    {
        _=name;CheckResources(source,expected,allocations);
    }

    private static void CheckResources(string source,int expected,int allocations)
    {
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var result=compilation.InterpretWithResources();
        Assert.Equal(expected,result.ExitCode);Assert.Equal(allocations,result.AllocationCount);Assert.Equal(allocations,result.DropCount);
        if(allocations==0){Assert.Equal(0,result.TotalAllocatedPayloadBytes);Assert.Equal(0,result.PeakLivePayloadBytes);}
    }

    [WindowsTheory]
    [MemberData(nameof(Native))]
    public async Task Native_results_include_both_optimization_levels(string name,string source,int expected,int allocations,bool optimize)
    {
        _=allocations;
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,name+".exe"),optimize);
        Assert.Equal(expected,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }

    [Theory]
    [InlineData("Span<Leaf> s=stackalloc Leaf[1];return 0;","SHP3047")]
    [InlineData("Span<Owner> s=stackalloc Owner[1];return 0;","SHP3047")]
    [InlineData("Span<Span<int>> s=stackalloc Span<int>[1];return 0;","SHP3047")]
    [InlineData("Span<Row> s=stackalloc Row[1];return 0;","SHP3047")]
    [InlineData("Span<int?> s=stackalloc int?[1];return 0;","SHP3047")]
    [InlineData("Span<string> s=stackalloc string[1];return 0;","SHP3047")]
    [InlineData("Span<int> s=stackalloc int[-1];return 0;","SHP3047")]
    [InlineData("Span<int> s=stackalloc int[2]{1};return 0;","SHP3047")]
    [InlineData("int n=1;Span<int> s=stackalloc int[n]{1};return 0;","SHP3047")]
    [InlineData("Span<int> s=stackalloc[]{};return 0;","SHP3047")]
    [InlineData("Span<int> s=stackalloc int[true];return 0;","SHP1004")]
    [InlineData("Span<int> s=stackalloc int[]{true};return 0;","SHP1004")]
    [InlineData("Span<int> s=stackalloc[]{1,true};return 0;","SHP1004")]
    [InlineData("Span<byte> s=stackalloc int[1];return 0;","SHP1004")]
    [InlineData("ReadOnlySpan<int> s=stackalloc int[]{3};s[0]=7;return 0;","SHP3006")]
    [InlineData("Span<int> s=stackalloc int[]{3};ReadOnlySpan<int> t=s;s[0]=7;return t[0];","OWN2002")]
    [InlineData("Span<int> s=stackalloc int[]{3};ref int x=ref s[0];s.Fill(7);return x;","OWN2002")]
    [InlineData("Span<int> s=stackalloc int[]{3,5,7,9};s[..3].CopyTo(s[1..]);return Sum(s);","OWN2002")]
    public void Invalid_elements_lengths_types_and_borrows_are_rejected(string body,string code)
    {
        var compilation=FrontendTests.Compile(Source(body));
        Assert.False(compilation.Success);Assert.Contains(compilation.Diagnostics,d=>d.Code==code);
        Assert.DoesNotContain(compilation.Diagnostics,d=>d.Code=="SHP0001");
    }

    [Theory]
    [InlineData("static Span<int> Bad()=>stackalloc int[]{7};")]
    [InlineData("static ReadOnlySpan<int> Bad(){ReadOnlySpan<int> s=stackalloc int[]{7};return s;}")]
    [InlineData("static Span<int> Bad()=>Echo(stackalloc int[]{7});")]
    [InlineData("static ref int Bad(){Span<int> s=stackalloc int[]{7};return ref s[0];}")]
    [InlineData("static Row Bad(){Row r=new Row(stackalloc int[]{7});return r;}")]
    [InlineData("static ReadOnlySpan<int> Bad(bool b,ReadOnlySpan<int> input)=>b?input:stackalloc int[]{7};")]
    [InlineData("static ReadOnlySpan<int> Bad(bool b)=>b?ReadOnlySpan<int>.Empty:stackalloc int[0];")]
    [InlineData("static T Bad<T>() where T:struct {Span<T> s=stackalloc T[1];return s[0];}")]
    public void Local_storage_cannot_escape_even_when_empty_or_hidden_by_a_call(string helper)
    {
        var compilation=FrontendTests.Compile(Source("return 0;",helper));
        Assert.False(compilation.Success);Assert.DoesNotContain(compilation.Diagnostics,d=>d.Code=="SHP0001");
        Assert.Throws<InvalidOperationException>(()=>compilation.EmitLlvm());
    }

    public static IEnumerable<object[]> Panics()
    {
        yield return [Source("return Fail(-1);","static int Fail(int n){Span<int> s=stackalloc int[n];return s.Length;}")];
        yield return [Source("Span<int> s=stackalloc int[0];return s[0];")];
        yield return [Source("Span<int> s=stackalloc int[]{3};return s[^0];")];
    }

    public static IEnumerable<(string Source,string[] Events)> ResourceTraces()
    {
        yield return (Source("Span<int> s=stackalloc int[]{3,5};s.Fill(7);return Sum(s);"),[]);
        yield return (Source("Span<int> s=stackalloc int[]{3,5};int[] a=s.ToArray();return a[0]+a[1];"),["a1:8","d1"]);
        yield return (Source("Span<bool> s=stackalloc bool[257];return s[256]?1:0;"),[]);
    }

    [Fact]
    public void Every_method_exit_ends_all_internal_stack_roots()
    {
        var compilation=FrontendTests.Compile(Source("if(Choose())return 7;Span<int> s=stackalloc int[]{3};return s[0];"));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        foreach(var function in compilation.Lir!.Functions)
            foreach(var block in function.Blocks.Where(b=>b.Terminator is LirReturn))
                foreach(var root in function.Slots.Where(s=>s.IsStackBuffer))
                    Assert.Single(block.Instructions.OfType<LirStorageDead>(),dead=>dead.Slot==root);
    }

    [Theory]
    [MemberData(nameof(Panics))]
    public void Dynamic_invalid_lengths_and_indexes_panic(string source)
    {
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Throws<SharpestPanicException>(()=>compilation.Interpret());
    }

    public static IEnumerable<object[]> NativePanics()=>Panics().SelectMany(c=>new[]{c.Append(false).ToArray(),c.Append(true).ToArray()});
    [WindowsTheory]
    [MemberData(nameof(NativePanics))]
    public async Task Native_invalid_lengths_and_indexes_exit_with_panic(string source,bool optimize)
    {
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,"panic.exe"),optimize);
        Assert.Equal(70,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int DynamicBuffer(int length,int seed);

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Dynamic_export_probes_multiple_stack_pages_and_keeps_caller_arguments(bool optimize)
    {
        const string source="""
            using System;
            public static class Api {
                public static int Run(int length,int seed){
                    Span<int> values=stackalloc int[length];
                    if(length==0)return seed;
                    values[0]=seed;values[^1]+=7;
                    int result=length;
                    for(int i=0;i<values.Length;i++)result=(result*31)^values[i];
                    return result;
                }
            }
            """;
        var compilation=Compilation.CreateLibrary(new SourceFile("dynamic.sp",source));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Contains("alloca i32, i64",compilation.EmitLibraryLlvm([new("run","Api.Run")]));
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildLibraryAsync(compilation,Path.Combine(directory.Path,"dynamic.dll"),[new("run","Api.Run")],optimize);
        var module=NativeLibrary.Load(build.LibraryPath);
        try
        {
            var run=Marshal.GetDelegateForFunctionPointer<DynamicBuffer>(NativeLibrary.GetExport(module,"run"));
            foreach(int length in new[]{0,1,2,1023,1024,1025,32767,32768,32769})
                foreach(int seed in new[]{int.MinValue,-1,0,7,int.MaxValue})
                {
                    int expected=length==0?seed:length;
                    for(int i=0;i<length;i++)expected=unchecked((expected*31)^((i==0?seed:0)+(i==length-1?7:0)));
                    Assert.Equal(expected,run(length,seed));
                }
        }
        finally{NativeLibrary.Free(module);}
    }
}

using System.Runtime.InteropServices;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ObjectInitializationTests
{
    public static IEnumerable<object[]> Cases()
    {
        yield return ["scalar","public int Value;","Box x=new(){Value=n};return x.Value;",1];
        yield return ["omitted","public int Value;","Box x=new();return x.Value+7;",1];
        yield return ["partial","public int Value;public int Other;","Box x=new(){Value=n};return x.Value+x.Other;",1];
        yield return ["reordered","public int Value;public int Other;","int i=0;Box x=new(){Other=++i,Value=++i};return x.Value+x.Other+4;",1];
        yield return ["mixed-width","public byte Byte;public bool Flag;public char Unit;public int Value;","Box x=new(){Byte=(byte)seed,Flag=true,Unit=(char)n,Value=n};return x.Flag?x.Value+(int)x.Unit-x.Byte-4:0;",1];
        yield return ["copy-struct","public Pair Value;","Box x=new(){Value=new Pair{Left=n,Flag=true,Unit=(char)seed}};return x.Value.Flag?x.Value.Left:0;",1];
        yield return ["nullable-bool","public bool? Flag;public int Value;","Box x=new(){Flag=n>0?true:null,Value=n};return x.Flag.HasValue&&x.Flag.Value?x.Value:0;",1];
        yield return ["omitted-niche","public bool? Flag;public int Value;","Box x=new(){Value=n};return x.Flag is null?x.Value:0;",1];
        yield return ["owned","public Leaf Value;","Box x=new(){Value=New(n)};return x.Value.Value;",2];
        yield return ["owned-pair","public Owner Value;","Box x=new(){Value=new Owner{Left=New(n),Right=New(seed)}};return x.Value.Left.Value;",3];
        yield return ["partial-owned","public Leaf Value;public int Other;","Box x=new(){Value=New(n)};return x.Value.Value+x.Other;",2];
        yield return ["nullable-owned","public Leaf? Value;","Box x=new(){Value=n>0?New(n):null};return x.Value is null?0:n;",2];
        yield return ["omitted-nullable","public Leaf? Value;public int Other;","Box x=new(){Other=n};return x.Value is null?x.Other:0;",1];
        yield return ["array","public int[] Values;","Box x=new(){Values=new int[]{n}};return x.Values[0];",2];
        yield return ["list","public List<int> Values;","List<int> a=new(1);a.Add(n);Box x=new(){Values=a};return x.Values[0];",2];
        yield return ["text","public string Value;","Box x=new(){Value=\"seven\"};return x.Value==\"seven\"?7:0;",1];
        yield return ["conditional","public Leaf Value;public int Other;","Box x=new(){Value=n>0?New(n):New(seed),Other=seed};return x.Value.Value;",2];
        yield return ["switch","public Leaf Value;","Box x=new(){Value=n switch{7=>New(7),_=>New(seed)}};return x.Value.Value;",2];
        yield return ["replace-field","public Leaf Value;","Box x=new(){Value=New(seed)};x.Value=New(n);return x.Value.Value;",3];
        yield return ["move-field","public Leaf Value;","Box x=new(){Value=New(n)};Leaf a=x.Value;return a.Value;",2];
        yield return ["same-variable","public int Value;","Box x=new(){Value=seed};x=new Box{Value=x.Value+4};return x.Value;",2];
        yield return ["generic","public Wrapper<int> Value;","Box x=new(){Value=new Wrapper<int>{Value=n}};return x.Value.Value;",1];
        yield return ["generic-owned","public GenericBox<Leaf> Value;","Box x=new(){Value=new GenericBox<Leaf>{Value=New(n)}};return x.Value.Value.Value;",3];
        yield return ["empty","","Box x=new();return n;",1];
        yield return ["zero-sized-field","public Empty Value;","Box x=new(){Value=new Empty()};return n;",1];
    }

    internal static string Source(string fields,string body,int n=7,int seed=3)=>"""
        using System;
        using System.Collections.Generic;
        class Leaf{public int Value;}
        struct Owner{public Leaf Left;public Leaf Right;}
        struct Pair{public int Left;public bool Flag;public char Unit;}
        struct Wrapper<T>{public T Value;}
        class GenericBox<T>{public T Value;}
        struct Empty{}
        class Box{FIELDS}
        public static class Program{
            static Leaf New(int value)=>new Leaf{Value=value};
            public static int Run(int n,int seed){BODY}
            public static int Main()=>Run(N,SEED);
        }
        """.Replace("FIELDS",fields).Replace("BODY",body).Replace("Run(N,SEED)",$"Run({n},{seed})");

    [Theory] [MemberData(nameof(Cases))]
    public void Values_resources_and_initialized_fields(string name,string fields,string body,int allocations)
    {
        _=name;var source=Source(fields,body);var c=FrontendTests.Compile(source);
        Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        _=c.EmitLibraryLlvm([new("run","Program.Main")]);
        Assert.Equal(7,CSharpDifferentialTests.ExecuteCSharp(source));
        var r=c.InterpretWithResources();Assert.Equal(7,r.ExitCode);Assert.Equal(allocations,r.AllocationCount);Assert.Equal(allocations,r.DropCount);
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Kernel(int n,int seed);

    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Poisoned_storage_preserves_fields_defaults_and_cleanup(bool optimize)
    {
        using var d=new TestDirectory();var toolchain=NativeToolchain.Discover();
        foreach(var row in Cases())
        {
            var name=(string)row[0];var fields=(string)row[1];var body=(string)row[2];
            var c=FrontendTests.Compile(Source(fields,body));Assert.True(c.Success,string.Join("\n",c.Diagnostics));
            var ir=ArrayInitializationTests.Poison(c.EmitLibraryLlvm([new("run","Program.Run")]));
            var stem=Path.Combine(d.Path,name);NativeLlvm.EmitObject(ir,stem+".obj",optimize,c.Lir!.LayoutTypes);
            var linked=await ProcessRunner.RunAsync(toolchain.LinkerPath,["/nologo","/machine:x64","/dll","/noentry","/nodefaultlib",
                "/out:"+stem+".dll",stem+".obj",toolchain.Kernel32Path,toolchain.RuntimeLibraryPath!,
                Path.Combine(Path.GetDirectoryName(toolchain.RuntimeLibraryPath)!,"libvcruntime.lib"),"/export:run=sharpest_export_run"]);
            Assert.True(linked.ExitCode==0,linked.StandardOutput+linked.StandardError);
            var module=NativeLibrary.Load(stem+".dll");
            try
            {
                var run=Marshal.GetDelegateForFunctionPointer<Kernel>(NativeLibrary.GetExport(module,"run"));
                foreach(var n in new[]{-17,0,1,7,257,int.MinValue,int.MaxValue})
                foreach(var seed in new[]{-3,0,3,int.MaxValue})
                {
                    var expected=FrontendTests.Compile(Source(fields,body,n,seed)).Interpret();
                    Assert.Equal(expected,run(n,seed));
                }
            }
            finally{NativeLibrary.Free(module);}
        }
    }

    internal static IEnumerable<(string Source,string[] Events)> ResourceTraces()
    {
        yield return (Source("public Leaf Value;","Box x=new(){Value=New(3)};x.Value=New(7);return x.Value.Value;"),["a1:8","a2:4","a3:4","d2","d3","d1"]);
        yield return (Source("public Leaf Value;public bool? Flag;","Box x=new(){Value=New(7)};return x.Flag is null?7:0;"),["a1:16","a2:4","d2","d1"]);
        yield return (Source("public Owner Value;","Box x=new(){Value=new Owner{Left=New(2),Right=New(5)}};Leaf a=x.Value.Left;return a.Value+x.Value.Right.Value;"),["a1:16","a2:4","a3:4","d2","d3","d1"]);
    }

    [WindowsTheory]
    [InlineData(false,false)] [InlineData(false,true)]
    [InlineData(true,false)] [InlineData(true,true)]
    public async Task Panicking_initializer_keeps_abort_semantics(bool reverse,bool optimize)
    {
        var fields="public Leaf Child;public int Number;";
        var body=reverse?"Box x=new(){Number=7/n,Child=New(7)};return x.Number;"
            :"Box x=new(){Child=New(7),Number=7/n};return x.Number;";
        var c=FrontendTests.Compile(Source(fields,body,n:0));Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        Assert.Throws<SharpestPanicException>(()=>c.Interpret());
        using var d=new TestDirectory();var build=await NativeBuild.BuildAsync(c,Path.Combine(d.Path,"panic.exe"),optimize);
        Assert.Equal(70,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }

    [WindowsTheory]
    [InlineData("ret ptr %p")]
    [InlineData("%bits=ptrtoint ptr %p to i64\n call void @observe(i64 %bits)\n ret ptr null")]
    [InlineData("store ptr %p, ptr @escaped\n ret ptr null")]
    [InlineData("%v=load volatile i32, ptr %p\n call void @observe(i64 7)\n ret ptr null")]
    [InlineData("store volatile i32 7, ptr %p\n ret ptr null")]
    [InlineData("call void @capture(ptr %p)\n ret ptr null")]
    public void Observable_uninitialized_allocations_remain_on_the_heap(string body)
    {
        var ir="""
            declare noalias ptr @sharpest_alloc_uninit(i64) allocsize(0) allockind("alloc,uninitialized") "alloc-family"="sharpest_alloc"
            declare void @sharpest_drop(ptr allocptr) allockind("free") "alloc-family"="sharpest_alloc"
            declare void @observe(i64)
            declare void @capture(ptr)
            @escaped=global ptr null
            define ptr @probe(i32 %input){
              %p=call ptr @sharpest_alloc_uninit(i64 4)
              store i32 %input, ptr %p
            BODY
            }
            """.Replace("BODY",body);
        using var d=new TestDirectory();var path=Path.Combine(d.Path,"probe.ll");
        NativeLlvm.EmitObject(ir,Path.Combine(d.Path,"probe.obj"),true,codegenIrPath:path);
        Assert.Contains("@sharpest_alloc_uninit(i64 4)",File.ReadAllText(path));
    }
}

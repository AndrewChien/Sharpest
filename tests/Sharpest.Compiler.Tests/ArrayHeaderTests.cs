using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ArrayHeaderTests
{
    public static IEnumerable<object[]> Cases()
    {
        yield return ["int", "int", "seed+i", "(int)view[i]"];
        yield return ["byte", "byte", "(byte)(seed+i)", "(int)view[i]"];
        yield return ["char", "char", "(char)(seed+i*31)", "(int)view[i]"];
        yield return ["bool", "bool", "((seed+i)&1)==0", "view[i]?1:0"];
        yield return ["empty-value", "Empty", "new Empty()", "i+1"];
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Nested_array_headers_preserve_csharp_values(string name,string type,string value,string read)
    {
        _=name;
        foreach(var n in new[]{0,1,7,17})
        foreach(var seed in new[]{-17,7,int.MinValue,int.MaxValue})
        {
            var source=Source(type,value,read,n,seed);
            var compilation=FrontendTests.Compile(source);
            Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
            var result=compilation.InterpretWithResources();
            Assert.Equal(CSharpDifferentialTests.ExecuteCSharp(source),result.ExitCode);
            Assert.Equal(result.AllocationCount,result.DropCount);
        }
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Runtime_length_field_headers_preserve_native_values(bool optimize)
    {
        using var directory=new TestDirectory();
        var toolchain=NativeToolchain.Discover();
        foreach(var item in Cases())
        {
            var name=(string)item[0];var type=(string)item[1];var value=(string)item[2];var read=(string)item[3];
            var compilation=FrontendTests.Compile(Source(type,value,read));
            Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
            var stem=Path.Combine(directory.Path,name);
            NativeLlvm.EmitObject(compilation.EmitLibraryLlvm([new("run","Program.Run")]),stem+".obj",optimize,compilation.Lir!.LayoutTypes);
            var link=await ProcessRunner.RunAsync(toolchain.LinkerPath,["/nologo","/machine:x64","/dll","/noentry","/nodefaultlib",
                "/out:"+stem+".dll",stem+".obj",toolchain.Kernel32Path,toolchain.RuntimeLibraryPath!,
                Path.Combine(Path.GetDirectoryName(toolchain.RuntimeLibraryPath)!,"libvcruntime.lib"),"/export:run=sharpest_export_run"]);
            Assert.True(link.ExitCode==0,link.StandardOutput+link.StandardError);
            var module=NativeLibrary.Load(stem+".dll");
            try
            {
                var run=Marshal.GetDelegateForFunctionPointer<Kernel>(NativeLibrary.GetExport(module,"run"));
                foreach(var n in new[]{0,1,7,17,257})
                foreach(var seed in new[]{-17,7,int.MinValue,int.MaxValue})
                    Assert.Equal(FrontendTests.Compile(Source(type,value,read,n,seed)).Interpret(),run(n,seed));
            }
            finally { NativeLibrary.Free(module); }
        }
    }

    [WindowsTheory]
    [InlineData(true)]
    public void Release_eliminates_the_wrapper_but_keeps_runtime_array_storage(bool optimize)
    {
        var compilation=FrontendTests.Compile("""
            using System;
            public class Buffer { public char[] Data; }
            public static class Program {
                public static int Run(int n,int seed) {
                    Buffer b=new() { Data=new char[n] };
                    for(int i=0;i<b.Data.Length;i++) b.Data[i]=(char)(seed+i*31);
                    ReadOnlySpan<char> view=b.Data;
                    int result=view.Length;
                    for(int i=0;i<view.Length;i++) result=unchecked(result*31)^(int)view[i];
                    return result;
                }
                public static int Main()=>Run(7,3);
            }
            """);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        using var directory=new TestDirectory();
        var codegenPath=Path.Combine(directory.Path,"header.codegen.ll");
        NativeLlvm.EmitObject(compilation.EmitLibraryLlvm([new("run","Program.Run")]),
            Path.Combine(directory.Path,"header.obj"),optimize,compilation.Lir!.LayoutTypes,codegenPath);
        var codegen=File.ReadAllText(codegenPath);
        var body=Regex.Match(codegen,@"define i32 @sharpest_export_run\([^\n]+\{(?<body>[\s\S]*?)^}",RegexOptions.Multiline);
        Assert.True(body.Success,codegen);
        var allocations=Regex.Matches(body.Groups["body"].Value,@"call[^\n]*@sharpest_alloc\(i64 (?<size>[^)]+)\)");
        Assert.Single(allocations);
        Assert.StartsWith("%",allocations[0].Groups["size"].Value);
        Assert.Contains("@sharpest_dealloc",body.Groups["body"].Value);
    }

    public static IEnumerable<(string Source,string[] Events)> ResourceTraces()
    {
        yield return (ResourceSource("Holder h=new() { Value=new() { Data=new int[] { 1,7 } } }; h.Value.Data=new int[] { 9 }; return h.Value.Data[0];"),
            ["a1:16","a2:8","a3:4","d2","d3","d1"]);
        yield return (ResourceSource("Holder h=new() { Value=new() { Data=new int[] { 1,7 } } }; int[] a=h.Value.Data; h.Value.Data=new int[0]; return a[1]+h.Value.Data.Length;"),
            ["a1:16","a2:8","d2","d1"]);
        yield return (ResourceSource("Shelf s=new() { Data=new Leaf[] { new() { Value=7 } } }; s.Data[0]=new() { Value=9 }; return s.Data[0].Value;"),
            ["a1:16","a2:8","a3:4","a4:4","d3","d4","d2","d1"]);
        yield return (ResourceSource("Shelf s=new() { Data=new Leaf[0] }; Span<Leaf> view=s.Data; return view.Slice(0).Length;"),
            ["a1:16","d1"]);
    }

    private static string ResourceSource(string body)=>"""
        using System;
        public struct Owner { public int[] Data; }
        public class Holder { public Owner Value; }
        public class Leaf { public int Value; }
        public class Shelf { public Leaf[] Data; }
        public static class Program { public static int Main() { BODY } }
        """.Replace("BODY",body);

    private static string Source(string type,string value,string read,int n=7,int seed=3)=>"""
        using System;
        public struct Empty { }
        public struct Owner { public TYPE[] Data; }
        public class Holder { public Owner Value; }
        public static class Program {
            public static int Run(int n,int seed) {
                Holder h=new() { Value=new() { Data=new TYPE[n] } };
                for(int i=0;i<h.Value.Data.Length;i++) h.Value.Data[i]=VALUE;
                int start=n==0?0:1;
                ReadOnlySpan<TYPE> whole=h.Value.Data;
                ReadOnlySpan<TYPE> view=whole.Slice(start);
                int result=h.Value.Data.Length;
                for(int i=0;i<view.Length;i++) result=unchecked(result*31)^(READ);
                return result;
            }
            public static int Main()=>Run(N,SEED);
        }
        """.Replace("TYPE",type).Replace("VALUE",value).Replace("READ",read)
            .Replace("Run(N,SEED)",$"Run({n},{seed})");

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Kernel(int n,int seed);
}

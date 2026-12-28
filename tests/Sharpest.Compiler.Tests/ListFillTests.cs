using System.Runtime.InteropServices;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ListFillTests
{
    public static IEnumerable<object[]> Cases()
    {
        yield return ["scalar", "List<int> a=new(n);for(int i=0;i<n;i++)a.Add(seed+i);return Fold(in a);"];
        yield return ["factory", "List<int> a=new(n);for(int i=0;i<n;i++)a.Add(Value(i,seed));return Fold(in a);"];
        yield return ["named", "List<int> a=new(n);for(int i=0;i<n;i++)a.Add(Value(seed:seed,i:i));return Fold(in a);"];
        yield return ["constant", "List<int> a=new(3);for(int i=0;i<3;i++)a.Add(seed+i);return Fold(in a);"];
        yield return ["empty", "List<int> a=new(0);for(int i=0;i<0;i++)a.Add(seed);return Fold(in a);"];
        yield return ["nested", "List<int> a=new(n);for(int i=0;i<n;++i){{a.Add((seed+i)*3);}}return Fold(in a);"];
        yield return ["owned", "List<Leaf> a=new(n);for(int i=0;i<n;i++)a.Add(Make(Value(i,seed)));int sum=0;foreach(var v in a)sum=sum*31+v.Value;return sum;"];
        yield return ["inline-owned", "List<Leaf> a=new(n);for(int i=0;i<n;i++)a.Add(new(){Value=seed+i});return a.Count==0?0:a[n-1].Value;"];
        yield return ["copy-struct", "List<Point> a=new(n);for(int i=0;i<n;i++)a.Add(new(){X=i,Y=seed});return a.Count==0?0:a[n-1].X+a[n-1].Y;"];
        yield return ["owned-struct", "List<Entry> a=new(n);for(int i=0;i<n;i++)a.Add(Entry(i,seed));return a.Count==0?0:a[n-1].Left.Value+a[n-1].Right.Value;"];
        yield return ["byte", "List<byte> a=new(n);for(int i=0;i<n;i++)a.Add((byte)(seed+i));return a.Count==0?0:a[n-1];"];
        yield return ["char", "List<char> a=new(n);for(int i=0;i<n;i++)a.Add((char)(seed+i));return a.Count==0?0:a[n-1];"];
        yield return ["bool", "List<bool> a=new(n);for(int i=0;i<n;i++)a.Add((i&1)==0);return a.Count==0?0:a[n-1]?1:2;"];
        yield return ["default", "List<Point> a=new(n);for(int i=0;i<n;i++)a.Add(default);return a.Count==0?0:a[n-1].X;"];
        yield return ["zero-sized", "List<Empty> a=new(n);for(int i=0;i<n;i++)a.Add(new());return a.Count+a.Capacity;"];
        yield return ["control", "List<int> a=new(n);for(int i=0;i<n;i++){int v=Value(i,seed);a.Add(v);}return Fold(in a);"];
        yield return ["intervening", "List<int> a=new(n);seed++;for(int i=0;i<n;i++)a.Add(seed+i);return Fold(in a);"];
        yield return ["prefix", "List<int> a=new(n);a.Add(seed);for(int i=0;i<n;i++)a.Add(i);return Fold(in a);"];
        yield return ["different-bound", "List<int> a=new(n+1);for(int i=0;i<n;i++)a.Add(seed+i);return Fold(in a);"];
        yield return ["bound-identity", "int end=n;List<int> a=new(n);for(int i=0;i<end;i++)a.Add(seed+i);return Fold(in a);"];
        yield return ["start", "List<int> a=new(n);for(int i=1;i<n;i++)a.Add(seed+i);return Fold(in a);"];
        yield return ["step", "List<int> a=new(n);for(int i=0;i<n;i+=2)a.Add(seed+i);return Fold(in a);"];
        yield return ["inclusive", "List<int> a=new(n);for(int i=0;i<=n;i++)a.Add(seed+i);return Fold(in a);"];
        yield return ["changed-bound", "List<int> a=new(n);for(int i=0;i<n;i++)a.Add(n--);return Fold(in a);"];
        yield return ["changed-index", "List<int> a=new(n);for(int i=0;i<n;i++)a.Add(i++);return Fold(in a);"];
        yield return ["assignment", "List<int> a=new(n);for(int i=0;i<n;i++)a.Add(n=0);return Fold(in a);"];
        yield return ["ref-call", "List<int> a=new(n);for(int i=0;i<n;i++)a.Add(Shrink(ref n));return Fold(in a);"];
        yield return ["in-call", "List<int> a=new(n);for(int i=0;i<n;i++)a.Add(Read(in seed));return Fold(in a);"];
        yield return ["ref-result", "List<int> a=new(n);for(int i=0;i<n;i++)a.Add(Get(ref seed));return Fold(in a);"];
        yield return ["instance", "Point p=new(){X=seed};List<int> a=new(n);for(int i=0;i<n;i++)a.Add(p.Read(i));return Fold(in a);"];
        yield return ["borrowed-read", "ref int value=ref seed;List<int> a=new(n);for(int i=0;i<n;i++)a.Add(value);return Fold(in a);"];
        yield return ["borrowed-bound", "ref int limit=ref n;List<int> a=new(limit);for(int i=0;i<limit;i++)a.Add(seed+i);return Fold(in a);"];
        yield return ["receiver-read", "List<int> a=new(n);for(int i=0;i<n;i++)a.Add(a.Count);return Fold(in a);"];
        yield return ["field", "Holder h=new(){Values=new(n)};for(int i=0;i<n;i++)h.Values.Add(seed+i);return Fold(in h.Values);"];
        yield return ["two-adds", "List<int> a=new(n);for(int i=0;i<n;i++){a.Add(i);a.Add(seed);}return Fold(in a);"];
        yield return ["break", "List<int> a=new(n);for(int i=0;i<n;i++){if(i==2)break;a.Add(seed+i);}return Fold(in a);"];
        yield return ["continue", "List<int> a=new(n);for(int i=0;i<n;i++){if(i==2)continue;a.Add(seed+i);}return Fold(in a);"];
        yield return ["return", "List<int> a=new(n);for(int i=0;i<n;i++){if(i==2)return Fold(in a);a.Add(seed+i);}return Fold(in a);"];
        yield return ["dynamic-capacity", "List<int> a=new(Size(n));for(int i=0;i<n;i++)a.Add(seed+i);return Fold(in a);"];
    }

    [Theory] [MemberData(nameof(Cases))]
    public void Fresh_and_mutating_fills_preserve_csharp_values(string name,string body)
    {
        _=name;var source=Source(body);var c=FrontendTests.Compile(source);
        Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        Assert.Equal(CSharpDifferentialTests.ExecuteCSharp(source),c.Interpret());
    }

    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Dynamic_fills_preserve_all_values_with_poisoned_spare_storage(bool optimize)
    {
        using var directory=new TestDirectory();var toolchain=NativeToolchain.Discover();
        foreach(var item in Cases())
        {
            var name=(string)item[0];var body=(string)item[1];var c=FrontendTests.Compile(Source(body));
            Assert.True(c.Success,string.Join("\n",c.Diagnostics));
            var ir=ArrayInitializationTests.Poison(c.EmitLibraryLlvm([new("run","Program.Run")]));
            var stem=Path.Combine(directory.Path,name);
            NativeLlvm.EmitObject(ir,stem+".obj",optimize,c.Lir!.LayoutTypes,stem+".codegen.ll");
            var link=await ProcessRunner.RunAsync(toolchain.LinkerPath,["/nologo","/machine:x64","/dll","/noentry","/nodefaultlib",
                "/out:"+stem+".dll",stem+".obj",toolchain.Kernel32Path,toolchain.RuntimeLibraryPath!,
                Path.Combine(Path.GetDirectoryName(toolchain.RuntimeLibraryPath)!,"libvcruntime.lib"),"/export:run=sharpest_export_run"]);
            Assert.True(link.ExitCode==0,link.StandardOutput+link.StandardError);
            var module=NativeLibrary.Load(stem+".dll");
            try
            {
                var run=Marshal.GetDelegateForFunctionPointer<Kernel>(NativeLibrary.GetExport(module,"run"));
                foreach(var n in new[]{0,1,2,7,17,257})
                foreach(var seed in new[]{int.MinValue,-17,0,7,int.MaxValue})
                    Assert.True(FrontendTests.Compile(Source(body,n,seed)).Interpret()==run(n,seed),$"{name}: n={n}, seed={seed}");
            }
            finally { NativeLibrary.Free(module); }
        }
    }

    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Filling_exact_capacity_keeps_later_growth_and_owned_drops(bool optimize)
    {
        var source=Source("List<Leaf> a=new(n);for(int i=0;i<n;i++)a.Add(Make(i));a.Add(Make(11));int sum=0;foreach(var v in a)sum+=v.Value;return sum+a.Capacity;",2);
        var c=FrontendTests.Compile(source);Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        Assert.Equal(16,CSharpDifferentialTests.ExecuteCSharp(source));
        var resources=c.InterpretWithResources();Assert.Equal(16,resources.ExitCode);
        Assert.Equal(4,resources.AllocationCount);Assert.Equal(4,resources.DropCount);Assert.Equal(1,resources.ReallocationCount);
        using var directory=new TestDirectory();var build=await NativeBuild.BuildAsync(c,Path.Combine(directory.Path,"grow.exe"),optimize);
        Assert.Equal(16,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }

    [WindowsTheory]
    [InlineData(-1,false)] [InlineData(-1,true)] [InlineData(int.MinValue,false)] [InlineData(int.MinValue,true)]
    public async Task Negative_capacity_still_panics_before_the_empty_loop(int n,bool optimize)
    {
        var c=FrontendTests.Compile(Source("List<int> a=new(n);for(int i=0;i<n;i++)a.Add(i);return a.Count;",n));
        Assert.True(c.Success,string.Join("\n",c.Diagnostics));Assert.Throws<SharpestPanicException>(()=>c.Interpret());
        using var directory=new TestDirectory();var build=await NativeBuild.BuildAsync(c,Path.Combine(directory.Path,"panic.exe"),optimize);
        Assert.Equal(70,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }

    internal static IEnumerable<(string Source,string[] Events)> ResourceTraces()
    {
        yield return(Source("List<int> a=new(n);for(int i=0;i<n;i++)a.Add(Value(i,seed));return 7;",3),["a1:12","d1"]);
        yield return(Source("List<Leaf> a=new(n);for(int i=0;i<n;i++)a.Add(Make(i));return 7;",2),["a1:16","a2:4","a3:4","d2","d3","d1"]);
        yield return(Source("List<Entry> a=new(n);for(int i=0;i<n;i++)a.Add(Entry(i,seed));return 7;",2),["a1:32","a2:4","a3:4","a4:4","a5:4","d2","d3","d4","d5","d1"]);
        yield return(Source("List<Leaf> a=new(n);for(int i=0;i<n;i++)a.Add(Make(i));a.Add(Make(11));return 7;",2),["a1:16","a2:4","a3:4","a4:4","r1:32","d2","d3","d4","d1"]);
        yield return(Source("List<Empty> a=new(n);for(int i=0;i<n;i++)a.Add(new());return 7;",3),[]);
        yield return(Source("List<Leaf> a=new(n);for(int i=0;i<n;i++)a.Add(Make(i));return 7;",0),[]);
    }

    private static string Source(string body,int n=7,int seed=3)=>"""
        using System.Collections.Generic;
        class Leaf { public int Value; }
        struct Point { public int X,Y; public int Read(int i)=>X+i; }
        struct Entry { public Leaf Left,Right; }
        struct Empty { }
        struct Holder { public List<int> Values; }
        public static class Program {
            static int Value(int i,int seed)=>(i*17+seed)&65535;
            static int Size(int n)=>n;
            static Leaf Make(int value)=>new(){Value=value};
            static Entry Entry(int i,int seed)=>new(){Left=Make(i),Right=Make(seed)};
            static int Shrink(ref int n)=>n--;
            static int Read(in int value)=>value;
            static ref int Get(ref int value)=>ref value;
            static int Fold(in List<int> a){int sum=0;foreach(var v in a)sum=unchecked(sum*31+v);return sum;}
            public static int Run(int n,int seed) { BODY }
            public static int Main()=>Run(N,SEED);
        }
        """.Replace("BODY",body).Replace("Run(N,SEED)",$"Run({n},{seed})");

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Kernel(int n,int seed);
}

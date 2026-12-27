using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class StructStorePackingTests
{
    public static IEnumerable<object[]> Cases()
    {
        foreach(var stack in new[]{false,true})
        foreach(var row in stack?StackSpanFillPackingTests.Cases():SpanFillPackingTests.Cases())
        {
            var source=(string)row[1];
            var type=Regex.Match(source,@"(\w+) value=").Groups[1].Value;
            Assert.NotEmpty(type);
            source=source.Replace("public static class Program {",$"public struct Holder {{public {type} Value;public int Sentinel;}}\npublic static class Program {{\nstatic void Assign(ref {type} target,{type} value){{target=value;}}");
            var view=stack?"values.Slice(1,n)":"values.AsSpan(1,n)";
            Assert.Contains(view+".Fill(value);",source);
            source=source.Replace(view+".Fill(value);",$"Holder holder=new(){{Sentinel=91}};holder.Value=value;\nfor(int j=1;j<=n;j++)values[j]=holder.Value;\nif(holder.Sentinel!=91)return 5;");
            source=source.Replace(view+".Clear();",$"for(int j=1;j<=n;j++)Assign(ref values[j],default({type}));");
            yield return [(stack?"stack-":"heap-")+row[0],source,stack];
        }
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Whole_array_field_and_ref_stores_match_csharp(string name,string source,bool stack)
    {
        _=name;
        Assert.Equal(0,CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var result=compilation.InterpretWithResources();
        Assert.Equal(0,result.ExitCode);
        Assert.Equal(stack?1:8,result.AllocationCount);Assert.Equal(stack?1:8,result.DropCount);
    }

    public static IEnumerable<object[]> Native()=>Cases().SelectMany(c=>new[]{c.Append(false).ToArray(),c.Append(true).ToArray()});

    [WindowsTheory]
    [MemberData(nameof(Native))]
    public async Task Native_whole_stores_preserve_fields_and_sentinels(string name,string source,bool stack,bool optimize)
    {
        _=stack;
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,name+".exe"),optimize);
        Assert.Equal(0,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Run();

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Dirty_allocations_preserve_whole_values(bool optimize)
    {
        using var directory=new TestDirectory();var toolchain=NativeToolchain.Discover();
        foreach(var row in Cases())
        {
            var compilation=FrontendTests.Compile((string)row[1]);
            Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
            var ir=ArrayInitializationTests.Poison(compilation.EmitLibraryLlvm([new("run","Program.Main")]));
            if((bool)row[2])
            {
                var stack=Assert.Single(compilation.Lir!.Functions.SelectMany(f=>f.Blocks).SelectMany(b=>b.Instructions).OfType<LirStackAlloc>());
                var size=TargetLayout.Get(((ArrayTypeSymbol)stack.Target.Type).ElementType).Size;
                int matches=0;
                ir=Regex.Replace(ir,@"(?m)^  (%r\d+) = alloca [^,\r\n]+, i64 (%r\d+|\d+), align \d+\r?$",m=>
                {
                    int id=matches++;
                    return m.Value+$"\n  %store_poison_bytes{id} = mul i64 {m.Groups[2].Value}, {size}\n  call void @llvm.memset.p0.i64(ptr {m.Groups[1].Value}, i8 -91, i64 %store_poison_bytes{id}, i1 true)";
                });
                Assert.Equal(1,matches);
            }
            var stem=Path.Combine(directory.Path,(string)row[0]);
            NativeLlvm.EmitObject(ir,stem+".obj",optimize,compilation.Lir!.LayoutTypes);
            var link=await ProcessRunner.RunAsync(toolchain.LinkerPath,["/nologo","/machine:x64","/dll","/noentry","/nodefaultlib","/out:"+stem+".dll",stem+".obj",toolchain.Kernel32Path,
                toolchain.RuntimeLibraryPath!,Path.Combine(Path.GetDirectoryName(toolchain.RuntimeLibraryPath)!,"libvcruntime.lib"),"/export:run=sharpest_export_run"]);
            Assert.True(link.ExitCode==0,link.StandardOutput+link.StandardError);
            var module=NativeLibrary.Load(stem+".dll");
            try{Assert.Equal(0,Marshal.GetDelegateForFunctionPointer<Run>(NativeLibrary.GetExport(module,"run"))());}
            finally{NativeLibrary.Free(module);}
        }
    }
}

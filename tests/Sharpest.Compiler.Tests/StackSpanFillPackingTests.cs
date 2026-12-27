using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class StackSpanFillPackingTests
{
    public static IEnumerable<object[]> Cases()
    {
        foreach(var row in SpanFillPackingTests.Cases())
        {
            if((string)row[0]=="niche-fallback")continue; // Variant elements are not stackalloc elements.
            int matches=0;
            var source=Regex.Replace((string)row[1],@"(\w+)\[\] values=new \1\[n\+2\];",m=>
            {
                matches++;
                return $"Span<{m.Groups[1].Value}> values=stackalloc {m.Groups[1].Value}[n+2];";
            });
            Assert.Equal(1,matches);
            source=source.Replace("values.AsSpan(1,n)","values.Slice(1,n)");
            yield return [row[0],source];
        }
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Full_fields_sentinels_snapshots_and_defaults_match_csharp(string name,string source)
    {
        _=name;
        Assert.Equal(0,CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var result=compilation.InterpretWithResources();
        Assert.Equal(0,result.ExitCode);
        // Only the seven-element counts array is on the heap.
        Assert.Equal(1,result.AllocationCount);Assert.Equal(1,result.DropCount);
    }

    public static IEnumerable<object[]> Native()=>Cases().SelectMany(c=>new[]{c.Append(false).ToArray(),c.Append(true).ToArray()});

    [WindowsTheory]
    [MemberData(nameof(Native))]
    public async Task Native_stack_fill_and_clear_preserve_all_fields(string name,string source,bool optimize)
    {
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
    public async Task Dirty_stack_fill_and_clear_preserve_all_fields(bool optimize)
    {
        using var directory=new TestDirectory();var toolchain=NativeToolchain.Discover();
        foreach(var row in Cases())
        {
            var compilation=FrontendTests.Compile((string)row[1]);
            Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
            var stack=Assert.Single(compilation.Lir!.Functions.SelectMany(f=>f.Blocks).SelectMany(b=>b.Instructions).OfType<LirStackAlloc>());
            var size=TargetLayout.Get(((ArrayTypeSymbol)stack.Target.Type).ElementType).Size;
            var ir=ArrayInitializationTests.Poison(compilation.EmitLibraryLlvm([new("run","Program.Main")]));
            int matches=0;
            ir=Regex.Replace(ir,@"(?m)^  (%r\d+) = alloca [^,\r\n]+, i64 (%r\d+|\d+), align \d+\r?$",m=>
            {
                int id=matches++;
                return m.Value+$"\n  %fill_poison_bytes{id} = mul i64 {m.Groups[2].Value}, {size}\n  call void @llvm.memset.p0.i64(ptr {m.Groups[1].Value}, i8 -91, i64 %fill_poison_bytes{id}, i1 true)";
            });
            Assert.Equal(1,matches);
            var stem=Path.Combine(directory.Path,(string)row[0]);
            NativeLlvm.EmitObject(ir,stem+".obj",optimize,compilation.Lir.LayoutTypes);
            var link=await ProcessRunner.RunAsync(toolchain.LinkerPath,["/nologo","/machine:x64","/dll","/noentry","/nodefaultlib","/out:"+stem+".dll",stem+".obj",toolchain.Kernel32Path,
                toolchain.RuntimeLibraryPath!,Path.Combine(Path.GetDirectoryName(toolchain.RuntimeLibraryPath)!,"libvcruntime.lib"),"/export:run=sharpest_export_run"]);
            Assert.True(link.ExitCode==0,link.StandardOutput+link.StandardError);
            var module=NativeLibrary.Load(stem+".dll");
            try{Assert.Equal(0,Marshal.GetDelegateForFunctionPointer<Run>(NativeLibrary.GetExport(module,"run"))());}
            finally{NativeLibrary.Free(module);}
        }
    }
}

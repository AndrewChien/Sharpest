using System.Reflection;
using System.Text.RegularExpressions;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ArrayCopyTests
{
    [Theory]
    [MemberData(nameof(ArrayCopyCases.All),MemberType=typeof(ArrayCopyCases))]
    public void Copies_and_from_end_indices_preserve_values_and_independent_ownership(string name,string source,int expected,int allocations)
    {
        _=name;
        Assert.Equal(expected,CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var actual=compilation.InterpretWithResources();
        Assert.Equal(expected,actual.ExitCode);
        Assert.Equal(allocations,actual.AllocationCount);
        Assert.Equal(allocations,actual.DropCount);
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Native_values_and_cleanup_match_each_case(bool optimize)
    {
        using var directory=new TestDirectory();
        foreach(var row in ArrayCopyCases.All())
        {
            var compilation=FrontendTests.Compile((string)row[1]);
            Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
            var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,(string)row[0]+".exe"),optimize);
            Assert.Equal((int)row[2],(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
        }
    }

    [Theory]
    [InlineData("Leaf[] a=new Leaf[0];return a[..].Length;","SHP3035")]
    [InlineData("Entry[] a=new Entry[0];return a[..].Length;","SHP3035")]
    [InlineData("string[] a=new string[0];return a[..].Length;","SHP3035")]
    [InlineData("List<Leaf> a=new();return a.ToArray().Length;","SHP3035")]
    [InlineData("List<Entry> a=new();return a.ToArray().Length;","SHP3035")]
    [InlineData("List<string> a=new();return a.ToArray().Length;","SHP3035")]
    [InlineData("List<int> a=new();return a.ToArray(1).Length;","SHP3035")]
    [InlineData("List<int> a=new();return a.ToArray(value:1).Length;","SHP3035")]
    [InlineData("int[] a={1,2};return a[Replace(ref a)..].Length;","OWN2002")]
    [InlineData("int[] a={1,2};return a[..Replace(ref a)].Length;","OWN2002")]
    [InlineData("int[] a={1,2};return a[^Replace(ref a)];","OWN2002")]
    [InlineData("int[] a={1};ref int r=ref a[0];var b=a[..];return r+b[0];","OWN2002")]
    [InlineData("int[] a={1};Span<int> s=a;var b=a[..];return s[0]+b[0];","OWN2002")]
    [InlineData("List<int> a=new(3);a.Add(7);var s=System.Runtime.InteropServices.CollectionsMarshal.AsSpan(a);var b=a.ToArray();return s[0]+b[0];","OWN2002")]
    public void Unsupported_owning_copies_and_conflicting_borrows_are_rejected(string body,string code)
    {
        var compilation=FrontendTests.Compile(ArrayCopyCases.Source(body));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,d=>d.Code==code);
        Assert.Throws<InvalidOperationException>(()=>compilation.EmitLlvm());
    }

    public static IEnumerable<object[]> InvalidRanges()
    {
        foreach(var expression in new[]{"a[^0]","a[^4]","a[^(-1)]","a[^(-2147483648)]","a[^2147483647]",
            "a[3..2].Length","a[4..].Length","a[..4].Length","a[-1..].Length","a[..-1].Length",
            "a[^4..].Length","a[..^4].Length","a[^(-1)..].Length","a[..^(-1)].Length",
            "a[^(-2147483648)..].Length","a[..^(-2147483648)].Length","a[2147483647..].Length","a[..2147483647].Length",
            "a[^0..^1].Length","a[1..^3].Length"})
            yield return [expression];
    }

    [Theory]
    [MemberData(nameof(InvalidRanges))]
    public void Invalid_offsets_match_csharp_failures(string expression)
    {
        var source=ArrayCopyCases.Source("int[] a={1,2,3};return "+expression+";");
        var error=Assert.Throws<TargetInvocationException>(()=>CSharpDifferentialTests.ExecuteCSharp(source));
        Assert.True(error.InnerException is ArgumentOutOfRangeException or IndexOutOfRangeException,error.ToString());
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Throws<SharpestPanicException>(()=>compilation.Interpret());
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Invalid_offsets_panic_before_native_access(bool optimize)
    {
        using var directory=new TestDirectory();
        int index=0;
        foreach(var row in InvalidRanges())
        {
            var compilation=FrontendTests.Compile(ArrayCopyCases.Source("int[] a={1,2,3};return "+(string)row[0]+";"));
            var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,$"panic-{index++}.exe"),optimize);
            Assert.Equal(70,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
        }
    }

    [Theory]
    [InlineData("-1",true)]
    [InlineData("^(-1)",true)]
    [InlineData("2147483647",false)]
    public void Array_index_construction_preserves_endpoint_exception_order(string start,bool early)
    {
        var source=ArrayCopyCases.Source("int[] a={1,2,3};return a["+start+"..Divide(0)].Length;");
        var error=Assert.Throws<TargetInvocationException>(()=>CSharpDifferentialTests.ExecuteCSharp(source));
        Assert.Equal(early?typeof(ArgumentOutOfRangeException):typeof(DivideByZeroException),error.InnerException!.GetType());
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Contains(early?"端点不能为负数":"除数为零",Assert.Throws<SharpestPanicException>(()=>compilation.Interpret()).Message);
        var main=compilation.Lir!.Functions.Single(f=>f.Symbol.FullName=="Program.Main");
        var instructions=main.Blocks.SelectMany(b=>b.Instructions).ToList();
        int check=instructions.FindIndex(i=>i is LirRangeEndpoint),call=instructions.FindIndex(i=>i is LirCall c&&c.Function.Name=="Divide");
        Assert.True(check>=0&&call>check,"First Index validation precedes the second endpoint call.");
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Native_endpoint_validation_precedes_only_the_required_side_effects(bool optimize)
    {
        using var directory=new TestDirectory();
        var toolchain=NativeToolchain.Discover();
        int index=0;
        foreach(var (container,start,expected) in new[]{("int[]","-1",70),("int[]","^(-1)",70),
            ("int[]","2147483647",71),("ReadOnlySpan<int>","-1",71)})
        {
            var source="using System;static class Program{static int Last()=>1;public static int Main(){int[] a=new int[3];"+
                container+" s=a;return s["+start+"..Last()].Length;}}";
            var compilation=FrontendTests.Compile(source);
            Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
            int symbol=compilation.Hir!.Functions.Single(f=>f.Symbol.FullName=="Program.Last").Symbol.Id;
            // Give the second endpoint a process-visible marker, distinct from range panic (70).
            var pattern=@"(?m)^(define [^\r\n]* @s"+symbol+@"\([^\r\n]*\{)\r?\n[\s\S]*?^\}";
            var ir=compilation.EmitLlvm();
            Assert.Single(Regex.Matches(ir,pattern));
            ir=Regex.Replace(ir,pattern,"$1\n  call void @ExitProcess(i32 71)\n  unreachable\n}");
            var stem=Path.Combine(directory.Path,$"order-{index++}");
            NativeLlvm.EmitObject(ir,stem+".obj",optimize,compilation.Lir!.LayoutTypes);
            var startup=NativeCpuStartup.Emit(stem+".obj",library:false,optimize);
            var arguments=new List<string>{"/nologo","/machine:x64","/subsystem:console","/nodefaultlib","/opt:ref","/opt:icf",
                startup is null?"/entry:sharpest_entry":"/entry:sharpest_runtime_entry","/out:"+stem+".exe",stem+".obj",
                toolchain.Kernel32Path,toolchain.RuntimeLibraryPath!,Path.Combine(Path.GetDirectoryName(toolchain.RuntimeLibraryPath)!,"libvcruntime.lib")};
            if(startup is not null)arguments.Add(startup);
            var link=await ProcessRunner.RunAsync(toolchain.LinkerPath,arguments);
            Assert.True(link.ExitCode==0,link.StandardOutput+link.StandardError);
            Assert.Equal(expected,(await ProcessRunner.RunAsync(stem+".exe",[])).ExitCode);
        }
    }
}

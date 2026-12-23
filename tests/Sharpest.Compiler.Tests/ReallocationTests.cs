using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ReallocationTests
{
    [Theory]
    [InlineData("int", "i", 4, 76, 32)]
    [InlineData("bool", "true", 1, 19, 8)]
    public void Reference_reports_resizes_separately_from_new_allocations(string type,string value,long allocated,long resized,long peak)
    {
        var source=ListCases.Source($"List<{type}> a=new(1); for(int i=0;i<5;i++) a.Add({value}); var b=a.IntoArray(); return b.Length;");
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var result=compilation.InterpretWithResources();
        Assert.Equal(5,result.ExitCode);
        Assert.Equal(1,result.AllocationCount);
        Assert.Equal(1,result.DropCount);
        Assert.Equal(1,result.PeakLiveObjects);
        Assert.Equal(4,result.ReallocationCount);
        Assert.Equal(allocated,result.TotalAllocatedPayloadBytes);
        Assert.Equal(resized,result.TotalReallocatedPayloadBytes);
        Assert.Equal(peak,result.PeakLivePayloadBytes);
    }

    [WindowsTheory]
    [InlineData(false,false)]
    [InlineData(true,false)]
    [InlineData(false,true)]
    [InlineData(true,true)]
    public async Task Reallocation_failure_terminates_for_growth_and_shrink(bool optimize,bool shrink)
    {
        var source=ListCases.Source(shrink
            ? "List<int> a=new(5); a.Add(7); var b=a.IntoArray(); return b[0];"
            : "List<int> a=new(1); a.Add(3); a.Add(7); return a[1];");
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var ir=compilation.EmitLlvm();
        const string call="%resized = call ptr @HeapReAlloc(ptr %heap, i32 0, ptr %object, i64 %size)";
        Assert.Contains(call,ir);
        ir=ir.Replace(call,"%resized = inttoptr i64 0 to ptr")
            .Replace("allockind(\"realloc,uninitialized\") \"alloc-family\"=\"sharpest_alloc\"","")
            .Replace("ptr allocptr %object","ptr %object");
        using var directory=new TestDirectory();
        var obj=Path.Combine(directory.Path,"failed.obj");
        var exe=Path.Combine(directory.Path,"failed.exe");
        NativeLlvm.EmitObject(ir,obj,optimize,compilation.Lir!.Types);
        var toolchain=NativeToolchain.Discover();
        var link=await ProcessRunner.RunAsync(toolchain.LinkerPath,
            ["/nologo","/machine:x64","/subsystem:console","/entry:sharpest_entry","/nodefaultlib",$"/out:{exe}",obj,toolchain.Kernel32Path]);
        Assert.Equal(0,link.ExitCode);
        Assert.Equal(70,(await ProcessRunner.RunAsync(exe,[])).ExitCode);
    }
}

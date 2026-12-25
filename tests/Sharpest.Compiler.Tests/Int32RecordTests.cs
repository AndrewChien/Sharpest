using System.Runtime.InteropServices;
using System.Text;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class Int32RecordTests
{
    private static SourceFile[] Library => new[]{"Utf8.sp","Utf8Parser.sp","Int32Records.sp"}
        .Select(name=>new SourceFile(name,File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"TestInputs",name)))).ToArray();

    public static IEnumerable<object[]> Cases() => Int32RecordsProbe.Inputs().Take(32)
        .Concat(new[]{new byte[]{255,9,49},new byte[]{65,9,49,10,255,9,50}})
        .Select(data=>new object[]{Convert.ToHexString(data)});

    private static string Program(string hex)
    {
        var expected=Int32RecordsProbe.Oracle(Convert.FromHexString(hex));
        return $$"""
            static class Program
            {
                static int Main()
                {
                    byte[] data={{{string.Join(",",Convert.FromHexString(hex))}}};
                    int sum=123,count=123,error=123;
                    bool ok=Sharpest.Text.Int32Records.TrySum(data,out sum,out count,out error);
                    if (ok!={{(expected.Success?"true":"false")}} || sum!={{expected.Sum}} || count!={{expected.Count}} || error!={{expected.ErrorOffset}}) return 1;
                    if (data.Length>0) data[0]=65;
                    return 0;
                }
            }
            """;
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Hir_reports_first_bad_record_without_partial_aggregate_or_extra_allocations(string hex)
    {
        var compilation=Compilation.Create([..Library,new("program.sp",Program(hex))]);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var result=compilation.InterpretWithResources();
        Assert.Equal(0,result.ExitCode);
        Assert.Equal(hex.Length==0?0:1,result.AllocationCount);
        Assert.Equal(result.AllocationCount,result.DropCount);
        Assert.Equal(hex.Length/2,result.TotalAllocatedPayloadBytes);
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Same_source_preserves_CSharp_results(string hex) =>
        Assert.Equal(0,CSharpDifferentialTests.ExecuteCSharp(Program(hex),
            "using System;\n"+string.Join("\n",Library.Select(s=>s.Text.Replace("using System;","")))));

    [Fact]
    public void CSharp_library_passes_generated_whole_buffer_probe()
    {
        var report=Int32RecordsProbe.Validate((pointer,length,part)=>
        {
            var bytes=new byte[length];if(length>0) Marshal.Copy(pointer,bytes,0,length);
            return Sharpest.Records.Api.Summarize(bytes,part);
        },"CSharp");
        Assert.True(report.Inputs>5000);
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Foreign_whole_file_buffers_agree_with_oracle_and_preserve_input(bool optimize)
    {
        var compilation=Compilation.CreateLibrary([..Library,new("api.sp",File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"TestInputs","RecordsApi.sp")))]);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildLibraryAsync(compilation,Path.Combine(directory.Path,"records.dll"),[new("summarize","Sharpest.Records.Api.Summarize")],optimize);
        var report=Int32RecordsProbe.Run(build.LibraryPath,optimize?"SharpestO2":"SharpestO0");
        Assert.True(report.Inputs>5000);
    }

    [Fact]
    public void Single_pass_adapter_preserves_Hir_values_and_allocation_events()
    {
        foreach(object[] item in Cases())
        {
            string source=Program((string)item[0]).Replace(
                "bool ok=Sharpest.Text.Int32Records.TrySum(data,out sum,out count,out error);",
                "bool ok=Sharpest.Records.Api.SummarizeOnce(data,out sum,out count,out error)==1;");
            var compilation=Compilation.Create([..Library,
                new("api.sp",File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"TestInputs","RecordsApi.sp"))),new("program.sp",source)]);
            Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
            var result=compilation.InterpretWithResources();
            Assert.Equal(0,result.ExitCode);
            Assert.Equal(((string)item[0]).Length==0?0:1,result.AllocationCount);
            Assert.Equal(result.AllocationCount,result.DropCount);
        }
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Single_pass_export_preserves_every_whole_buffer_result(bool optimize)
    {
        var compilation=Compilation.CreateLibrary([..Library,new("api.sp",File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"TestInputs","RecordsApi.sp")))]);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        using var directory=new TestDirectory();
        var built=await NativeBuild.BuildLibraryAsync(compilation,Path.Combine(directory.Path,"records.dll"),
            [new("summarize_once","Sharpest.Records.Api.SummarizeOnce")],optimize);
        var report=SinglePassRecordsProbe.Run(built.LibraryPath,optimize?"SharpestOnceO2":"SharpestOnceO0");
        Assert.True(report.Inputs>5000);
    }
}

using System.Text;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class OwnedRecordBoundaryTests
{
    [WindowsTheory]
    [InlineData(false)] [InlineData(true)]
    public async Task Property_views_follow_the_original_owner_and_end_at_last_use(bool optimize)
    {
        var source=OwnedRecordCases.Source("""
            Message a=Make(7);
            var bytes=Bytes(in a);
            int first=bytes[0];
            a=Make(8);
            return first==55&&a.Text=="8"?7:0;
            ""","static ReadOnlySpan<byte> Bytes(in Message value)=>value.Text.AsBytes();");
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Equal(7,compilation.Interpret());
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,"property-view.exe"),optimize);
        Assert.Equal(7,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }

    [Theory]
    [InlineData("Message a=Make(7);var bytes=Bytes(in a);a=Make(8);return bytes[0];","static ReadOnlySpan<byte> Bytes(in Message value)=>value.Text.AsBytes();","OWN2002")]
    [InlineData("return 0;","static ReadOnlySpan<byte> Bad()=>Make(7).Text.AsBytes();","SHP3010")]
    [InlineData("return 0;","static string Bad(in Message value)=>value.Text;","OWN2006")]
    [InlineData("return 0;","static ref readonly string Bad(in Message value)=>ref value.Text;","SHP3009")]
    public void Readonly_payloads_cannot_outlive_or_be_moved_out_of_their_record(string body,string helper,string code)
    {
        var compilation=FrontendTests.Compile(OwnedRecordCases.Source(body,helper));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,d=>d.Code==code);
    }

    [Theory]
    [InlineData("readonly record struct R(string Value) { public static string ToString()=>\"x\"; }")]
    [InlineData("readonly record struct R(string Value) { public override int ToString()=>7; }")]
    [InlineData("struct R { public override string ToString()=>\"x\"; }")]
    [InlineData("readonly record struct R(string Value) { public override string ToString(int n)=>\"x\"; }")]
    public void Override_support_is_limited_to_the_actual_parameterless_record_method(string declaration)
    {
        var compilation=FrontendTests.Compile(declaration+" static class Program{static int Main()=>0;}");
        Assert.False(compilation.Success);
        Assert.NotEmpty(compilation.Diagnostics);
    }

    [WindowsTheory]
    [InlineData(false)] [InlineData(true)]
    public async Task String_record_hash_uses_all_utf8_bytes_without_consuming_text(bool optimize)
    {
        const string text="A中😀\0";
        int hash=unchecked((int)2166136261);
        foreach(byte b in Encoding.UTF8.GetBytes(text))hash=unchecked((hash^b)*16777619);
        int expected=unchecked(7*-1521134295+hash);
        var source=OwnedRecordCases.Source("Message a=new(7,\"A中😀\\0\");int hash=a.GetHashCode();return hash=="+
            expected+"&&a.Text==\"A中😀\\0\"?7:0;");
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Equal(7,compilation.Interpret());
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,"record-hash.exe"),optimize);
        Assert.Equal(7,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }
}

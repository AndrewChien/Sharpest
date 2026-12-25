using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class StaticPropertyBoundaryTests
{
    [WindowsTheory]
    [InlineData(false)] [InlineData(true)]
    public async Task A_getter_owned_result_can_be_borrowed_inside_its_full_expression(bool optimize)
    {
        var source=PropertyDefaultCases.Source("return Properties.Text.AsBytes()[0]==55&&Properties.Buffer.AsSpan()[0]==7?7:0;");
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Equal(7,compilation.Interpret());
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,"getter-view.exe"),optimize);
        Assert.Equal(7,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }

    [WindowsTheory]
    [InlineData(false)] [InlineData(true)]
    public async Task A_chained_getter_record_method_uses_a_readonly_temporary_receiver(bool optimize)
    {
        const string source="""
            readonly record struct Value(int Number){public int Read()=>Number;}
            static class Source{public static Value Item=>new(7);}
            static class Program{static int Main()=>Source.Item.Read();}
            """;
        Assert.Equal(7,CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Equal(7,compilation.Interpret());
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,"getter-method.exe"),optimize);
        Assert.Equal(7,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }

    [Theory]
    [InlineData("static class Program{static ReadOnlySpan<byte> Value=>Make().AsBytes();static string Make()=>$\"{7}\";static int Main()=>0;}")]
    [InlineData("static class Program{static int Value{get{int n;return n;}}static int Main()=>0;}")]
    [InlineData("static class Program{static int Value{get{if(false)return 7;}}static int Main()=>0;}")]
    [InlineData("static class Program{static int Value=>true;static int Main()=>0;}")]
    [InlineData("static class Program{static int Main=>7;}")]
    [InlineData("static class Program{static int Value=>7;static int Read(in int n)=>n;static int Main()=>Read(in Value);}")]
    public void Getters_preserve_definite_assignment_return_and_lifetime_checks(string source)
    {
        var compilation=FrontendTests.Compile("using System;"+source);
        Assert.False(compilation.Success);
        Assert.NotEmpty(compilation.Diagnostics);
        Assert.Throws<InvalidOperationException>(()=>compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("static class Values{public static int Main=>7;}static class Program{static int Main()=>Values.Main;}")]
    [InlineData("class Value{public int Number;}static class Properties{public static int Number=>99;}static class Program{static int Main(){Value Properties=new(){Number=7};return Properties.Number;}}")]
    public void Getter_names_and_value_shadowing_preserve_normal_resolution(string source)
    {
        Assert.Equal(7,CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Equal(7,compilation.Interpret());
    }
}

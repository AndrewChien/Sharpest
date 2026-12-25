using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ImportedStaticCallTests
{
    [Theory]
    [InlineData("using Library;","Api.Read()")]
    [InlineData("","Library.Api.Read()")]
    [InlineData("","global::Library.Api.Read()")]
    public void Static_calls_use_the_same_owner_resolution_as_types(string imports,string call)
    {
        var source=imports+" namespace Library { public static class Api { public static int Read()=>7; } } "+
            "static class Program{static int Main()=>"+call+";}";
        Assert.Equal(7,CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Equal(7,compilation.Interpret());
    }

    [Theory]
    [InlineData("using Library;","Api.Read<int>()")]
    [InlineData("","Library.Api.Read<int>()")]
    [InlineData("","global::Library.Api.Read<int>()")]
    public void Explicit_generic_static_calls_do_not_silently_discard_type_arguments(string imports,string call)
    {
        var source=imports+" namespace Library { public static class Api { public static int Read()=>7; } } "+
            "static class Program{static int Main()=>"+call+";}";
        var compilation=FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,d=>d.Code=="SHP0002");
        Assert.Throws<InvalidOperationException>(()=>compilation.EmitLlvm());
    }

    [Fact]
    public void Ambiguous_imported_static_owners_are_rejected()
    {
        var compilation=FrontendTests.Compile("""
            using A; using B;
            namespace A { public static class Api {public static int Read()=>1;} }
            namespace B { public static class Api {public static int Read()=>2;} }
            static class Program {static int Main()=>Api.Read();}
            """);
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,d=>d.Code=="SHP1007");
    }
}

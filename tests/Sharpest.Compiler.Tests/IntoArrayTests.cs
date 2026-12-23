using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class IntoArrayTests
{
    [Theory]
    [MemberData(nameof(IntoArrayCases.All), MemberType = typeof(IntoArrayCases))]
    public void Converted_values_agree_with_the_csharp_copying_reference(string name,string source,int expected,int allocations)
    {
        _=name;
        _=allocations;
        Assert.Equal(expected,CSharpDifferentialTests.ExecuteCSharp(source,IntoArrayCases.CSharpAdapter));
    }

    [Theory]
    [InlineData("List<Leaf> a=Build(1); Leaf[] b=a.IntoArray(); return a.Count;", "OWN2001")]
    [InlineData("List<Leaf> a=Build(1); Leaf[] b=a.IntoArray(); a.Add(Make(7)); return 0;", "OWN2001")]
    [InlineData("List<Leaf> a=Build(1); Leaf[] b=a.IntoArray(); Leaf[] c=a.IntoArray(); return 0;", "OWN2001")]
    [InlineData("List<Leaf> a=Build(1); ref Leaf r=ref a[0]; Leaf[] b=a.IntoArray(); return r.Value;", "OWN2002")]
    [InlineData("List<Leaf> a=Build(1); ref readonly int r=ref a[0].Value; Leaf[] b=a.IntoArray(); return r;", "OWN2002")]
    [InlineData("List<Leaf> a=Build(1); ref readonly List<Leaf> r=ref a; Leaf[] b=r.IntoArray(); return 0;", "OWN2006")]
    [InlineData("List<Leaf> a; Leaf[] b=a.IntoArray(); return 0;", "SHP2001")]
    [InlineData("List<Leaf> a=Build(1); int[] b=a.IntoArray(); return 0;", "SHP1004")]
    [InlineData("List<Leaf> a=Build(1); Leaf[] b=a.IntoArray(1); return 0;", "SHP3016")]
    [InlineData("Leaf[] a=new Leaf[0]; Leaf[] b=a.IntoArray(); return 0;", "SHP3016")]
    [InlineData("List<Leaf> a=Build(1); Leaf[] b=a.ToArray(); return 0;", "SHP1002")]
    [InlineData("Leaf[] a=Build(1).IntoArray(); Leaf x=a[0]; return x.Value;", "SHP3014")]
    [InlineData("Shelf h=new() { Values=Build(1) }; Leaf[] b=h.Values.IntoArray(); return h.Values.Count;", "OWN2001")]
    [InlineData("List<BoxedList> a=new(); a.Add(new() { Values=Build(1) }); Leaf[] b=a[0].Values.IntoArray(); return 0;", "SHP3014")]
    [InlineData("List<Leaf> a=Build(1); a.Add(Consume(a.IntoArray())); return 0;", "OWN2002")]
    public void Invalid_sources_and_ownership_conflicts_are_rejected(string body,string code)
    {
        var source=IntoArrayCases.Source(body).Replace("public static int Main()","static Leaf Consume(Leaf[] a) => Make(a.Length); public static int Main()");
        var compilation=FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,d=>d.Code==code);
        Assert.Throws<InvalidOperationException>(()=>compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("static Leaf[] Bad(in List<Leaf> a) => a.IntoArray();", "OWN2006")]
    [InlineData("static Leaf[] Bad(ref List<Leaf> a) => a.IntoArray();", "OWN2001")]
    [InlineData("static Leaf[] Bad(in Shelf h) => h.Values.IntoArray();", "OWN2006")]
    [InlineData("static ref Leaf[] Bad(List<Leaf> a) { Leaf[] b=a.IntoArray(); return ref b; }", "SHP3010")]
    [InlineData("static Span<Leaf> Bad(List<Leaf> a) { Leaf[] b=a.IntoArray(); return b; }", "SHP3010")]
    public void Function_contracts_prevent_in_consumption_and_dangling_results(string declaration,string code)
    {
        var compilation=FrontendTests.Compile(IntoArrayCases.Source("return 0;").Replace("public static int Main()",declaration+"\npublic static int Main()"));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,d=>d.Code==code);
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Converted_array_bounds_use_count_instead_of_the_former_capacity(bool optimize)
    {
        var compilation=FrontendTests.Compile(IntoArrayCases.Source("List<Leaf> a=new(7); a.Add(Make(1)); Leaf[] b=a.IntoArray(); return b[1].Value;"));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Throws<SharpestPanicException>(()=>compilation.Interpret());
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,"bounds.exe"),optimize);
        Assert.Equal(70,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }
}

using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class OwnedArrayTests
{
    [Theory]
    [InlineData("Leaf[] a=new Leaf[2]; return 0;", "SHP3012")]
    [InlineData("Entry[] a=new Entry[2]; return 0;", "SHP3012")]
    [InlineData("int n=0; Leaf[] a=new Leaf[n]; return 0;", "SHP3012")]
    [InlineData("Leaf[] a={ Make(7) }; Leaf value=a[0]; return value.Value;", "SHP3014")]
    [InlineData("Entry[] a={ MakeEntry(7) }; Leaf value=a[0].Left; return value.Value;", "SHP3014")]
    [InlineData("Leaf[] a={ Make(7) }; ref Leaf r=ref a[0]; Leaf value=r; return value.Value;", "SHP3014")]
    [InlineData("Leaf[] a={ Make(7) }; Leaf value=Identity(ref a[0]); return value.Value;", "SHP3014")]
    [InlineData("Leaf[] a={ Make(7) }; Leaf value=(a[0]=Make(9)); return value.Value;", "SHP3014")]
    [InlineData("Leaf[] a={ Make(7) }; Span<Leaf> s=a; Leaf value=s[0]; return value.Value;", "SHP3014")]
    [InlineData("Leaf[] a={ Make(7) }; ReadOnlySpan<Leaf> s=a; Leaf value=s[0]; return value.Value;", "SHP3014")]
    [InlineData("Leaf value=Make(7); Leaf[] a={ value,value }; return 0;", "OWN2001")]
    [InlineData("Leaf value=Make(7); Leaf[] a={ value }; return value.Value;", "OWN2001")]
    [InlineData("Leaf[] a=MakeArray(7); ref readonly Leaf r=ref a[0]; r.Value=9; return 0;", "SHP3006")]
    [InlineData("Leaf[] a=MakeArray(7); ReadOnlySpan<Leaf> s=a; s[0].Value=9; return 0;", "SHP3006")]
    [InlineData("Leaf[] a=MakeArray(7); Span<Leaf> s=a; a=MakeArray(1); return s[0].Value;", "OWN2002")]
    [InlineData("Leaf[] a=MakeArray(7); ref Leaf r=ref a[0]; a[1]=Make(9); return r.Value;", "OWN2002")]
    [InlineData("Leaf[] a=MakeArray(7); a[0]=Exchange(ref a[1],Make(9)); return 0;", "OWN2002")]
    public void Invalid_owned_element_initialization_moves_and_borrows_are_rejected(string body,string code)
    {
        var compilation=FrontendTests.Compile(OwnedArrayCases.Source(body));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,d=>d.Code==code);
        Assert.Throws<InvalidOperationException>(()=>compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("static Leaf Bad(ref Leaf value) { Leaf old=value; return old; }")]
    [InlineData("static void Bad(ref Entry value) { Leaf old=value.Left; }")]
    public void Element_replacement_contract_must_restore_an_initialized_value(string declaration)
    {
        var compilation=FrontendTests.Compile(OwnedArrayCases.Source("return 0;").Replace("public static int Main()",declaration+"\npublic static int Main()"));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,d=>d.Code=="OWN2001");
    }

    [Fact]
    public void Owning_struct_elements_are_inline_in_the_array_buffer()
    {
        var compilation=FrontendTests.Compile(OwnedArrayCases.Source("Entry[] a={ MakeEntry(7) }; return a.Length;"));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var entry=compilation.Hir!.Types.Single(t=>t.Name=="Entry");
        Assert.False(entry.IsCopy);
        Assert.Equal(24,TargetLayout.Get(entry).Size);
        Assert.Equal(8,TargetLayout.Get(entry).Alignment);
        var result=compilation.InterpretWithResources();
        Assert.Equal(3,result.AllocationCount);
        Assert.Equal(32,result.TotalAllocatedPayloadBytes);
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Out_of_bounds_owned_element_access_panics_before_dereference(bool optimize)
    {
        var compilation=FrontendTests.Compile(OwnedArrayCases.Source("Entry[] a={ MakeEntry(7) }; return a[1].Left.Value;"));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Throws<SharpestPanicException>(()=>compilation.Interpret());
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,"panic.exe"),optimize);
        Assert.Equal(70,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }

    [Fact]
    public void Internal_read_only_array_abi_preserves_returned_handle_addresses()
    {
        var compilation=FrontendTests.Compile(OwnedArrayCases.Source("return 0;"));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var functions=compilation.Lir!.Functions.Select(f=>f.Symbol).ToArray();
        Assert.True(functions.Single(f=>f.Name=="Accumulate").PassesArrayParts(0));
        Assert.False(functions.Single(f=>f.Name=="Freeze").PassesArrayParts(0));
        Assert.False(functions.Single(f=>f.Name=="Window").PassesArrayParts(0));
    }

    [WindowsTheory]
    [InlineData(true)]
    public async Task Recursive_read_only_array_calls_need_no_stack_handle_after_optimization(bool optimize)
    {
        var compilation=FrontendTests.Compile(OwnedArrayCases.Source("Leaf[] a=MakeArray(7); return Accumulate(in a,3);"));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,"read.exe"),optimize);
        Assert.Equal(56,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
        var ir=File.ReadAllText(Path.ChangeExtension(build.ExecutablePath,".codegen.ll"));
        Assert.DoesNotContain("alloca",ir);
    }
}

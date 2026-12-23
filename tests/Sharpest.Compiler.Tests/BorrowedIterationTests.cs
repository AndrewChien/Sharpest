using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class BorrowedIterationTests
{
    [Theory]
    [MemberData(nameof(BorrowedIterationCases.All), MemberType = typeof(BorrowedIterationCases))]
    public void Borrowed_values_agree_with_CSharp(string name,string source,int expected,int allocations)
    {
        _=name;
        _=allocations;
        // The .NET 10 Span enumerator implements ref-struct interfaces, requiring
        // C# 13 metadata support in the value oracle; the tested syntax is C# 12.
        Assert.Equal(expected,CSharpDifferentialTests.ExecuteCSharp(source,IterationCases.CSharpAdapter,
            Microsoft.CodeAnalysis.CSharp.LanguageVersion.CSharp13));
    }

    [Theory]
    [InlineData("List<Leaf> a=Build(2); foreach(var item in a) item.Value++; return 0;", "SHP3006")]
    [InlineData("List<Entry> a=new(1); a.Add(MakeEntry(1)); foreach(var item in a) item.Left.Value++; return 0;", "SHP3006")]
    [InlineData("List<Leaf> a=Build(2); foreach(var item in a) Take(item); return 0;", "SHP3014")]
    [InlineData("List<Entry> a=new(1); a.Add(MakeEntry(1)); foreach(var item in a) Take(item.Left); return 0;", "SHP3014")]
    [InlineData("List<Leaf> a=Build(2); foreach(var item in a) { ref Leaf r=ref item; } return 0;", "SHP3006")]
    [InlineData("List<Leaf> a=Build(2); foreach(var item in a) ReplaceLeaf(ref item); return 0;", "SHP3006")]
    [InlineData("List<Leaf> a=Build(2); foreach(var item in a) { a.Add(Make(7)); int n=item.Value; } return 0;", "OWN2002")]
    [InlineData("List<Leaf> a=Build(2); foreach(var item in a) a.Add(Make(7)); return 0;", "OWN2002")]
    [InlineData("List<Leaf> a=Build(2); foreach(var item in a) { a=Build(1); int n=item.Value; } return 0;", "OWN2002")]
    [InlineData("List<Leaf> a=Build(2); foreach(var item in a) { var it=a.IntoIter(); int n=item.Value; } return 0;", "OWN2002")]
    [InlineData("List<Leaf> a=Build(2); foreach(var item in a) { var b=a.IntoArray(); int n=item.Value; } return 0;", "OWN2002")]
    [InlineData("int[] a={ 1,2 }; foreach(var item in a) a[0]=7; return 0;", "OWN2002")]
    [InlineData("int[] a={ 1,2 }; foreach(ref var item in a) item++; return 0;", "SHP3017")]
    [InlineData("List<Leaf> a=Build(2); foreach(ref var item in a) {} return 0;", "SHP3017")]
    [InlineData("int[] a={ 1,2 }; ReadOnlySpan<int> s=a; foreach(ref var item in s) item++; return 0;", "SHP3006")]
    [InlineData("int[] a={ 1,2 }; foreach(ref readonly var item in a.AsSpan()) item++; return 0;", "SHP3006")]
    [InlineData("int[] a={ 1,2 }; foreach(var item in a) item++; return 0;", "SHP3006")]
    [InlineData("int[] a={ 1,2 }; foreach(Leaf item in a) {} return 0;", "SHP1004")]
    [InlineData("foreach(var item in 7) {} return 0;", "SHP3017")]
    [InlineData("List<Leaf> a=Build(2); var s=CollectionsMarshal.AsSpan(a); a.Add(Make(7)); return s.Length;", "OWN2002")]
    [InlineData("List<Leaf> a=Build(2); var s=CollectionsMarshal.AsSpan(a); var b=a.IntoArray(); return s.Length;", "OWN2002")]
    [InlineData("var s=CollectionsMarshal.AsSpan(Build(2)); return s.Length;", "SHP3013")]
    [InlineData("int[] a={ 1 }; var s=CollectionsMarshal.AsSpan(a); return 0;", "SHP3013")]
    [InlineData("List<Leaf> a=Build(2); var s=CollectionsMarshal.AsSpan(ref a); return 0;", "SHP3013")]
    [InlineData("List<Leaf> a=Build(2); foreach(ref var item in CollectionsMarshal.AsSpan(a)) Take(item); return 0;", "SHP3014")]
    [InlineData("int[] a={ 1,2 }; foreach(ref var item in a.AsSpan()) { foreach(ref var other in a.AsSpan()) other++; item++; } return 0;", "OWN2002")]
    public void Unsafe_moves_writes_and_invalid_forms_are_rejected(string body,string code)
    {
        var compilation=FrontendTests.Compile(BorrowedIterationCases.Source(body));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,d=>d.Code==code);
        Assert.Throws<InvalidOperationException>(()=>compilation.EmitLlvm());
    }

    [Fact]
    public void Only_the_private_foreach_index_has_a_bounds_proof()
    {
        var compilation=FrontendTests.Compile(BorrowedIterationCases.Source("int[] a={ 1,3 }; var s=a.AsSpan().Slice(1); foreach(ref var item in s) item++; return s[0];"));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var addresses=compilation.Lir!.Functions.Single(f=>f.Symbol.FullName=="Program.Main").Blocks.SelectMany(b=>b.Instructions).OfType<LirElementAddress>().ToArray();
        Assert.Single(addresses,a=>a.BoundsProven);
        Assert.Contains(addresses,a=>!a.BoundsProven && a.Index.Slot is null && a.Index.Constant==0);
        Assert.Equal(4,compilation.Interpret());
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task User_index_in_borrowed_iteration_still_panics(bool optimize)
    {
        var compilation=FrontendTests.Compile(BorrowedIterationCases.Source("List<Leaf> a=Build(2); var s=CollectionsMarshal.AsSpan(a).Slice(1); foreach(var item in s) return s[1].Value; return 0;"));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Throws<SharpestPanicException>(()=>compilation.Interpret());
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,"bounds.exe"),optimize);
        Assert.Equal(70,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }

    [Theory]
    [InlineData("static Span<Leaf> Bad(in List<Leaf> a) => CollectionsMarshal.AsSpan(a);", "SHP3006")]
    [InlineData("static ref Leaf Bad(Span<Leaf> s) { foreach(ref var item in s) return ref item; return ref s[0]; }", "SHP3010")]
    [InlineData("static ref readonly Leaf Bad(ReadOnlySpan<Leaf> s) { foreach(var item in s) return ref item; return ref s[0]; }", "SHP3010")]
    [InlineData("static Leaf Bad(in List<Leaf> a) { foreach(var item in a) return item; return Make(0); }", "SHP3014")]
    public void Readonly_and_escape_contracts_are_checked(string declaration,string code)
    {
        var source=BorrowedIterationCases.Source("return 0;").Replace("public static int Main()",declaration+"\npublic static int Main()");
        var compilation=FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,d=>d.Code==code);
    }
}

using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class IterationTests
{
    [Theory]
    [MemberData(nameof(IterationCases.All), MemberType = typeof(IterationCases))]
    public void Iteration_values_agree_with_the_managed_reference(string name,string source,int expected,int allocations)
    {
        _=name;
        _=allocations;
        Assert.Equal(expected,CSharpDifferentialTests.ExecuteCSharp(source,IterationCases.CSharpAdapter));
    }

    [Theory]
    [InlineData("List<Leaf> a=Build(1); var it=a.IntoIter(); return a.Count;", "OWN2001")]
    [InlineData("Leaf[] a=MakeArray(1); var it=a.IntoIter(); return a.Length;", "OWN2001")]
    [InlineData("var it=GetIterator(1); var moved=it; return SumIter(it);", "OWN2001")]
    [InlineData("var it=GetIterator(1); foreach(var item in it) {} return SumIter(it);", "OWN2001")]
    [InlineData("foreach(var item in Build(1).IntoIter()) { Take(item); return item.Value; } return 0;", "OWN2001")]
    [InlineData("List<Leaf> a=Build(1); ref int r=ref a[0].Value; var it=a.IntoIter(); return r;", "OWN2002")]
    [InlineData("Leaf[] a=MakeArray(1); ref Leaf r=ref a[0]; var it=a.IntoIter(); return r.Value;", "OWN2002")]
    [InlineData("var it=GetIterator(1); ref readonly OwnedIterator<Leaf> r=ref it; int n=SumIter(it); return Peek(in r);", "OWN2002")]
    [InlineData("var it=GetIterator(1); ref readonly OwnedIterator<Leaf> r=ref it; return SumIter(r);", "OWN2003")]
    [InlineData("OwnedIterator<Leaf> it=default; return 0;", "SHP3005")]
    [InlineData("OwnedIterator<Leaf> it=new(); return 0;", "SHP0002")]
    [InlineData("OwnedIterator<Leaf> it; foreach(var item in it) {} return 0;", "SHP2001")]
    [InlineData("var it=GetIterator(1); return it.Length;", "SHP3003")]
    [InlineData("var it=GetIterator(1); return it[0].Value;", "SHP3012")]
    [InlineData("List<OwnedIterator<Leaf>> a=new(); return 0;", "SHP3012")]
    [InlineData("OwnedIterator<Leaf>[] a=new OwnedIterator<Leaf>[0]; return 0;", "SHP3012")]
    [InlineData("OwnedIterator<List<Leaf>> a; return 0;", "SHP3012")]
    [InlineData("List<Leaf> a=Build(1); foreach(var item in a) {} return 0;", "SHP3017")]
    [InlineData("Leaf[] a=MakeArray(1); foreach(var item in a) {} return 0;", "SHP3017")]
    [InlineData("foreach(int item in Build(1).IntoIter()) {} return 0;", "SHP1004")]
    [InlineData("foreach(var item in Build(1).IntoIter()) item=Make(7); return 0;", "SHP3006")]
    [InlineData("foreach(var item in new int[] { 1 }.IntoIter()) item++; return 0;", "SHP3006")]
    [InlineData("foreach(var item in Build(1).IntoIter()) { ref Leaf r=ref item; } return 0;", "SHP3006")]
    [InlineData("foreach(var item in Build(1).IntoIter()) Change(ref item); return 0;", "SHP3006")]
    [InlineData("List<Entry> a=new(); a.Add(MakeEntry(1)); foreach(var item in a.IntoIter()) item.Tag++; return 0;", "SHP3006")]
    [InlineData("List<Entry> a=new(); a.Add(MakeEntry(1)); foreach(var item in a.IntoIter()) item.Left=Make(7); return 0;", "SHP3006")]
    [InlineData("foreach(ref Leaf item in MakeArray(1).IntoIter()) {} return 0;", "SHP0002")]
    [InlineData("await foreach(var item in Build(1).IntoIter()) {} return 0;", "SHP0002")]
    [InlineData("int item=0; foreach(var item in Build(1).IntoIter()) {} return 0;", "SHP1003")]
    [InlineData("foreach(var item in Build(1).IntoIter()) {} return item.Value;", "SHP1002")]
    [InlineData("var it=GetIterator(1); var other=it.IntoIter(); return 0;", "SHP3017")]
    [InlineData("List<Leaf> a=Build(1); var it=a.IntoIter(1); return 0;", "SHP3017")]
    [InlineData("List<Leaf> a=Build(1); a.Add(First(a.IntoIter())); return 0;", "OWN2002")]
    public void Invalid_iteration_sources_moves_and_binding_writes_are_rejected(string body,string code)
    {
        var source=IterationCases.Source(body).Replace("public static int Main()","static void Change(ref Leaf x) { x=Make(7); } public static int Main()");
        var compilation=FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,d=>d.Code==code);
        Assert.Throws<InvalidOperationException>(()=>compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("static void Bad(in List<Leaf> a) { var it=a.IntoIter(); }", "OWN2006")]
    [InlineData("static void Bad(in Leaf[] a) { var it=a.IntoIter(); }", "OWN2006")]
    [InlineData("static void Bad(ref List<Leaf> a) { var it=a.IntoIter(); }", "OWN2001")]
    [InlineData("static void Bad(in OwnedIterator<Leaf> it) { foreach(var item in it) {} }", "OWN2006")]
    [InlineData("static void Bad(ref OwnedIterator<Leaf> it) { foreach(var item in it) {} }", "OWN2001")]
    [InlineData("static ref Leaf Bad(OwnedIterator<Leaf> it) { foreach(var item in it) return ref item; Leaf a=Make(0); return ref a; }", "SHP3006")]
    [InlineData("static ref readonly Leaf Bad(OwnedIterator<Leaf> it) { foreach(var item in it) return ref item; Leaf a=Make(0); return ref a; }", "SHP3010")]
    [InlineData("static ref int Bad(OwnedIterator<Leaf> it) { foreach(var item in it) return ref item.Value; Leaf a=Make(0); return ref a.Value; }", "SHP3010")]
    public void Function_contracts_preserve_ref_inputs_and_prevent_escaping_iteration_storage(string declaration,string code)
    {
        var compilation=FrontendTests.Compile(IterationCases.Source("return 0;").Replace("public static int Main()",declaration+"\npublic static int Main()"));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,d=>d.Code==code);
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Incorrect_iterator_layout_is_rejected(bool optimize)
    {
        var compilation=FrontendTests.Compile(IterationCases.Source("var it=GetIterator(1); return SumIter(it);"));
        var ir=compilation.EmitLlvm().Replace("%sharpest.iterator = type { ptr, i32, i32 }","%sharpest.iterator = type { ptr, i32, i64 }");
        using var directory=new TestDirectory();
        Assert.Throws<InvalidOperationException>(()=>NativeLlvm.EmitObject(ir,Path.Combine(directory.Path,"bad.obj"),optimize,compilation.Lir!.Types));
    }
}

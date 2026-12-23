using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ListTests
{
    [Theory]
    [InlineData("List<Leaf> a=Build(1); List<Leaf> b=a; return a.Count;", "OWN2001")]
    [InlineData("List<Leaf> a=Build(1); a.Add(a[0]); return 0;", "SHP3014")]
    [InlineData("List<Entry> a=new(); a.Add(MakeEntry(1)); Leaf x=a[0].Left; return x.Value;", "SHP3014")]
    [InlineData("List<Leaf> a=new(); Leaf x=Make(1); a.Add(x); return x.Value;", "OWN2001")]
    [InlineData("List<Leaf> a=Build(1); ref Leaf r=ref a[0]; a.Add(Make(7)); return r.Value;", "OWN2002")]
    [InlineData("List<Leaf> a=Build(1); ref readonly Leaf r=ref a[0]; a.Add(Make(7)); return r.Value;", "OWN2002")]
    [InlineData("List<Leaf> a=Build(1); ref int r=ref a[0].Value; Append(ref a,7); return r;", "OWN2002")]
    [InlineData("List<Leaf> a=Build(1); ref Leaf r=ref a[0]; List<Leaf> b=a; return r.Value;", "OWN2002")]
    [InlineData("List<Leaf> a=Build(1); ref readonly List<Leaf> r=ref a; r.Add(Make(7)); return 0;", "SHP3006")]
    [InlineData("List<Leaf> a=Build(1); ref readonly List<Leaf> r=ref a; r[0]=Make(7); return 0;", "SHP3006")]
    [InlineData("List<Leaf> a; a.Add(Make(7)); return 0;", "SHP2001")]
    [InlineData("List<Leaf> a=default; return 0;", "SHP3005")]
    [InlineData("List<int> a=new(true); return 0;", "SHP1004")]
    [InlineData("List<int> a=new(); a.Add(true); return 0;", "SHP1004")]
    [InlineData("List<int> a=new(); a.Add(); return 0;", "SHP3015")]
    [InlineData("List<int> a=new(); a.Add(ref a[0]); return 0;", "SHP3015")]
    [InlineData("List<int> a=new(1,2); return 0;", "SHP3015")]
    [InlineData("List<int> a=new() { 1,2 }; return 0;", "SHP3015")]
    [InlineData("List<int> a=new(); a.Count=1; return 0;", "SHP3004")]
    [InlineData("List<int> a=new(); a.Capacity=1; return 0;", "SHP3004")]
    [InlineData("List<int> a=new(); return a.Length;", "SHP3003")]
    [InlineData("List<List<int>> a=new(); return 0;", "SHP3012")]
    [InlineData("List<int[]> a=new(); return 0;", "SHP3012")]
    public void Invalid_initialization_moves_and_relocation_borrows_are_rejected(string body,string code)
    {
        var compilation=FrontendTests.Compile(ListCases.Source(body));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,d=>d.Code==code);
        Assert.Throws<InvalidOperationException>(()=>compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("static void Bad(in List<Leaf> a) { a.Add(Make(7)); }", "SHP3006")]
    [InlineData("static void Bad(ref List<Leaf> a) { List<Leaf> old=a; }", "OWN2001")]
    [InlineData("static ref Leaf Bad(ref List<Leaf> a,int i) => ref a[i];", "SHP3010")]
    public void List_function_contracts_preserve_the_owner(string declaration,string code)
    {
        var compilation=FrontendTests.Compile(ListCases.Source("return 0;").Replace("public static int Main()",declaration+"\npublic static int Main()"));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,d=>d.Code==code);
    }

    [Theory]
    [InlineData("a.Add(Change(ref a));")]
    [InlineData("a.Add(Consume(a));")]
    [InlineData("a[0]=Change(ref a);")]
    [InlineData("a[ChangeIndex(ref a)]=Make(7);")]
    public void Receiver_reservations_reject_nested_growth_and_consumption(string body)
    {
        var source=ListCases.Source("List<Leaf> a=Build(1); "+body+" return 0;")
            .Replace("public static int Main()","""
                static Leaf Change(ref List<Leaf> a) { a.Add(Make(1)); return Make(7); }
                static Leaf Consume(List<Leaf> a) => Make(a.Count);
                static int ChangeIndex(ref List<Leaf> a) { a.Add(Make(1)); return 0; }
                public static int Main()
                """);
        var compilation=FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,d=>d.Code=="OWN2002");
    }

    public static IEnumerable<object[]> Panics()
    {
        foreach (var body in new[] {
            "int n=-1; List<Leaf> a=new(n); return a.Count;",
            "List<Leaf> a=new(4); return a[0].Value;",
            "List<Leaf> a=Build(2); return a[a.Count].Value;",
            "List<Leaf> a=Build(2); return a[-1].Value;" })
            foreach (var optimize in new[] { false,true }) yield return [body,optimize];
    }

    [WindowsTheory]
    [MemberData(nameof(Panics))]
    public async Task Spare_capacity_is_not_an_initialized_element(string body,bool optimize)
    {
        var compilation=FrontendTests.Compile(ListCases.Source(body));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Throws<SharpestPanicException>(()=>compilation.Interpret());
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,"panic.exe"),optimize);
        Assert.Equal(70,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Last_reference_use_can_precede_growth_and_replacement_can_return_the_old_element(bool optimize)
    {
        var source=ListCases.Source("List<Leaf> a=Build(1); ref Leaf r=ref a[0]; int n=r.Value; a.Add(Make(7)); Leaf old=Exchange(ref a[0],Make(9)); return n+old.Value+a[0].Value+a[1].Value;")
            .Replace("public static int Main()","static Leaf Exchange(ref Leaf target,Leaf value) { Leaf old=target; target=value; return old; }\npublic static int Main()");
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Equal(18,compilation.Interpret());
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,"reference.exe"),optimize);
        Assert.Equal(18,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Read_only_list_parts_include_capacity_and_returned_handles_keep_caller_storage(bool optimize)
    {
        var source=ListCases.Source("List<Leaf> a=Build(2); ref readonly List<Leaf> r=ref Freeze(in a); int n=r[1].Value; a.Add(Make(7)); return n+Recur(in a,3);")
            .Replace("public static int Main()","""
                static ref readonly List<Leaf> Freeze(in List<Leaf> a) => ref a;
                static int Recur(in List<Leaf> a,int depth) { if(depth==0) return a.Count+a.Capacity+a[0].Value; return Recur(in a,depth-1)+1; }
                public static int Main()
                """);
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var functions=compilation.Hir!.Functions.Select(f=>f.Symbol).ToArray();
        Assert.False(functions.Single(f=>f.Name=="Freeze").PassesListParts(0));
        Assert.True(functions.Single(f=>f.Name=="Recur").PassesListParts(0));
        Assert.Equal(13,compilation.Interpret());
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,"parts.exe"),optimize);
        Assert.Equal(13,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Incorrect_list_layout_is_rejected(bool optimize)
    {
        var compilation=FrontendTests.Compile(ListCases.Source("List<Leaf> a=new(2); return a.Count;"));
        var ir=compilation.EmitLlvm().Replace("%sharpest.list = type { ptr, i32, i32 }","%sharpest.list = type { ptr, i32, i64 }");
        using var directory=new TestDirectory();
        Assert.Throws<InvalidOperationException>(()=>NativeLlvm.EmitObject(ir,Path.Combine(directory.Path,"bad.obj"),optimize,compilation.Lir!.Types));
    }
}

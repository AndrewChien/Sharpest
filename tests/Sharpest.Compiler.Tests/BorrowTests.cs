using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class BorrowTests
{
    [Theory]
    [InlineData("int x=1; Two(ref x,ref x); return 0;", "OWN2002")]
    [InlineData("int x=1; return ReadAndChange(in x,ref x);", "OWN2002")]
    [InlineData("int x=1; return WithValue(in x,x=3);", "OWN2002")]
    [InlineData("int x=1; return Snapshot(ref x,x);", "SHP1004")]
    [InlineData("Node n=Make(1); return WithValue(in n.Value,Take(n));", "OWN2002")]
    [InlineData("Node n=Make(1); return ReadTwo(n,n=Make(2));", "OWN2002")]
    [InlineData("Node n; return Read(n);", "SHP2001")]
    [InlineData("int n; AddThree(ref n); return 0;", "SHP2001")]
    [InlineData("Point p; p.X=1; return ReadPoint(in p);", "SHP2001")]
    [InlineData("int x=1; AddThree(x); return 0;", "SHP1004")]
    [InlineData("return ReadInt(in 1);", "SHP3004")]
    [InlineData("AddThree(ref 1); return 0;", "SHP3004")]
    [InlineData("Node n=Make(1); return Take(in n);", "SHP1004")]
    [InlineData("Node n=Make(1); return Read(ref n);", "SHP1004")]
    public void Invalid_call_borrows_are_rejected(string body,string code)
    {
        var compilation = FrontendTests.Compile(BorrowCases.Source(body));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,d => d.Code==code && d.Location.Line>0);
        Assert.Throws<InvalidOperationException>(()=>compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("static void Bad(in Node n) { n.Value=3; }", "SHP3006")]
    [InlineData("static void Bad(in Node n) { n.Point.X++; }", "SHP3006")]
    [InlineData("static void Bad(in int n) { n=3; }", "SHP3006")]
    [InlineData("static void Bad(in Point n) { n.X++; }", "SHP3006")]
    [InlineData("static void Bad(in Node n) { Bump(ref n); }", "SHP3006")]
    [InlineData("static void Bad(in Node n) { AddThree(ref n.Value); }", "SHP3006")]
    [InlineData("static void Bad(in Node n) { Take(n); }", "OWN2006")]
    [InlineData("static Node Bad(in Node n) => n;", "OWN2006")]
    [InlineData("static void Bad(ref Node n) { Take(n); }", "OWN2001")]
    [InlineData("static Node Bad(ref Node n) => n;", "OWN2001")]
    [InlineData("static void Bad(ref Node n,bool flag) { Node old=n; if(flag) n=Make(2); }", "OWN2001")]
    [InlineData("static void Bad(out int n) { n=3; }", "SHP0002")]
    [InlineData("static ref int Bad(ref int n) { int copy=n; return ref copy; }", "SHP3010")]
    public void Borrowed_parameter_contracts_are_checked_in_the_body(string declaration,string code)
    {
        var compilation = FrontendTests.Compile(BorrowCases.Source("return 0;",declaration));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,d => d.Code==code);
    }

    [Fact]
    public void Borrow_only_class_functions_do_not_own_or_free_the_callers_storage()
    {
        var compilation = FrontendTests.Compile("""
            class Node { public int Value; }
            static class Program {
                static int Read(in Node n) => n.Value;
                static void Bump(ref Node n) { n.Value++; }
                static int Main() => 0;
            }
            """);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.DoesNotContain("@sharpest_drop",compilation.EmitLlvm());
        Assert.DoesNotContain("@HeapAlloc",compilation.EmitLlvm());
        Assert.Contains("ptr nocapture readonly",compilation.EmitLlvm());
        Assert.Contains("ptr noalias nocapture",compilation.EmitLlvm());
        Assert.All(compilation.Lir!.Functions.SelectMany(f=>f.Slots).Where(s=>s.IsBorrowed),s=>Assert.False(s.OwnsValue));
    }

    [Theory]
    [InlineData("in")]
    [InlineData("ref")]
    public void Borrowed_int_parameters_do_not_silently_enter_the_by_value_external_ABI(string mode)
    {
        var compilation=Compilation.CreateLibrary(new SourceFile("borrow.cs",$"static class Api {{ public static int Read({mode} int n) => n; }}"));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Throws<ArgumentException>(()=>compilation.EmitLibraryLlvm([new("read","Api.Read")]));
    }

    [WindowsTheory]
    [InlineData(true)]
    public void Recursive_readonly_object_borrows_do_not_reload_a_handle_in_release(bool optimize)
    {
        var compilation=Compilation.CreateLibrary(new SourceFile("recursive.cs","""
            class Node { public int Value; }
            static class Api {
                static int Read(in Node n,int depth,int salt) {
                    if(depth==0) return n.Value+salt;
                    return Read(n,depth-1,salt+1)+Read(n,depth-1,salt+3);
                }
                public static int Run(int seed) {
                    Node n=new() { Value=seed };
                    return Read(n,5,seed);
                }
            }
            """));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        using var directory=new TestDirectory();
        var codegenPath=Path.Combine(directory.Path,"recursive.codegen.ll");
        NativeLlvm.EmitObject(compilation.EmitLibraryLlvm([new("run","Api.Run")]),
            Path.Combine(directory.Path,"recursive.obj"),optimize,compilation.Lir!.Types,codegenPath);
        var codegen=File.ReadAllText(codegenPath);
        Assert.Contains("readonly",codegen);
        Assert.DoesNotContain("load ptr",codegen);
        Assert.DoesNotContain("alloca ptr",codegen);
    }
}

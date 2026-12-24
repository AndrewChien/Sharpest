using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class VariantReturnTests
{
    private const string Helpers = """
        static Option<Numbers> Pair(int value,int depth)
        {
            if(depth>0) return Pair(value+1,depth-1);
            if(value<0) return Option<Numbers>.None;
            return Option<Numbers>.Some(new() { First=value,Second=value*3 });
        }
        static Result<Wide,bool> WideResult(int value,int depth)
        {
            if(depth>0) return WideResult(value+1,depth-1);
            if(value<0) return Result<Wide,bool>.Err(true);
            return Result<Wide,bool>.Ok(new() { A=value,B=value+1,C=value+2 });
        }
        static Option<Owner> OwnedResult(int value,int depth)
        {
            if(depth>0) return OwnedResult(value+1,depth-1);
            return Option<Owner>.Some(Own(value));
        }
        static Option<Owner> ExchangeLarge(ref Option<Owner> source,int value)
        {
            var old=source; source=Option<Owner>.Some(Own(value)); return old;
        }
        static Option<Numbers> Clone(in Option<Numbers> value) => value;
        static Option<Owner> Upgrade(in Option<Owner> source,int value)
            => source.IsSome ? Option<Owner>.Some(Own(value)) : Option<Owner>.None;
        static ref Option<Numbers> Borrow(ref Option<Numbers> value) => ref value;
        static ref readonly Option<Numbers> ReadOnly(in Option<Numbers> value) => ref value;
        static Result<Flags,Numbers> Mixed(bool flag)
        {
            if(flag) return Result<Flags,Numbers>.Ok(new() { Flag=true,Value=-17 });
            return Result<Flags,Numbers>.Err(new() { First=-2147483648,Second=2147483647 });
        }
        """;

    public static IEnumerable<object[]> Cases()
    {
        yield return Case("recursive_copy", "var a=Pair(2,5); var b=Pair(-10,1); return a.Unwrap().First+a.Unwrap().Second+(b.IsNone ? 11 : 0);", 39, 0);
        yield return Case("recursive_result", "var a=WideResult(7,3); var b=WideResult(-1,0); var p=a.Unwrap(); return p.A+3*p.B+5*p.C+(b.UnwrapErr() ? 11 : 0);", 114, 0);
        yield return Case("recursive_owned", "var a=OwnedResult(3,4); Owner b=a.Unwrap(); return b.Child.Value+b.Tag;", 15, 1);
        yield return Case("ref_exchange", "var a=Option<Owner>.Some(Own(1)); var b=ExchangeLarge(ref a,7); return b.Unwrap().Child.Value+a.Unwrap().Child.Value;", 8, 2);
        yield return Case("borrowed_copy_assignment", "var a=Pair(7,0); a=Clone(in a); return a.Unwrap().First+a.Unwrap().Second;", 28, 0);
        yield return Case("borrowed_field_assignment", "Shelf h=new() { Item=Option<Owner>.Some(Own(1)),Outcome=Result<Leaf,Leaf>.Err(New(2)) }; h.Item=Upgrade(in h.Item,7); return h.Item.Unwrap().Child.Value+h.Outcome.UnwrapErr().Value;", 9, 4);
        yield return Case("reference_return", "var a=Pair(7,0); ref var b=ref Borrow(ref a); b=Option<Numbers>.None; return a.IsNone ? 7 : 0;", 7, 0);
        yield return Case("readonly_return", "var a=Pair(7,0); ref readonly var b=ref ReadOnly(in a); return b.Unwrap().First+b.Unwrap().Second;", 28, 0);
        yield return Case("mixed_representation", "var a=Mixed(true); var b=Mixed(false); var p=a.Unwrap(); var q=b.UnwrapErr(); return p.Flag && p.Value==-17 && q.First==-2147483648 && q.Second==2147483647 ? 7 : 0;", 7, 0);
    }

    internal static string Source(string body) => VariantCases.Source(body,Helpers);

    private static object[] Case(string name,string body,int expected,int allocations) =>
        [name,Source(body),expected,allocations];

    public static IEnumerable<object[]> Native() => Cases().SelectMany(c => new[] { c.Append(false).ToArray(),c.Append(true).ToArray() });

    [Theory]
    [MemberData(nameof(Cases))]
    public void Return_values_match_independent_execution(string name,string source,int expected,int allocations)
    {
        _=name;
        Assert.Equal(expected,CSharpDifferentialTests.ExecuteCSharp(source,VariantCases.CSharpAdapter));
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var result=compilation.InterpretWithResources();
        Assert.Equal(expected,result.ExitCode);
        Assert.Equal(allocations,result.AllocationCount);
        Assert.Equal(allocations,result.DropCount);
    }

    [WindowsTheory]
    [MemberData(nameof(Native))]
    public async Task Native_returns_preserve_payloads_and_borrows(string name,string source,int expected,int allocations,bool optimize)
    {
        _=allocations;
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,name+".exe"),optimize);
        Assert.Equal(expected,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }

    [Theory]
    [InlineData("Option<bool>",false)]
    [InlineData("Option<int>",false)]
    [InlineData("Option<Leaf>",false)]
    [InlineData("Result<int,bool>",false)]
    [InlineData("Option<Numbers>",true)]
    [InlineData("Option<Owner>",true)]
    [InlineData("Result<Flags,Numbers>",true)]
    [InlineData("Result<Wide,Leaf>",true)]
    public void Only_large_value_returns_use_disjoint_result_storage(string type,bool indirect)
    {
        var compilation=FrontendTests.Compile(VariantCases.Source("return 0;",$"static {type} Echo({type} value) => value;"));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var function=compilation.Hir!.Functions.Single(f => f.Symbol.Name=="Echo").Symbol;
        var ir=compilation.EmitLlvm();
        var body=Regex.Match(ir,$@"^define internal [^\n]* @s{function.Id}\(.*?^}}",RegexOptions.Multiline|RegexOptions.Singleline).Value;
        Assert.NotEmpty(body);
        if(indirect)
        {
            Assert.StartsWith("define internal void",body);
            Assert.Contains("ptr noalias sret(",body);
            Assert.Contains($"i64 {TargetLayout.Get(function.ReturnType).Size}, i1 false)",body);
        }
        else Assert.DoesNotContain("sret(",body);
    }

    [WindowsTheory]
    [InlineData(true)]
    public async Task Actual_variant_field_kernel_vectorizes_without_aggregate_merges(bool optimize)
    {
        var source=await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory,"TestInputs","VariantKernels.sp"));
        var compilation=Compilation.CreateLibrary(new SourceFile("Kernels.sp",source));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildLibraryAsync(compilation,Path.Combine(directory.Path,"fields.dll"),
            [new("fields","Sharpest.Variants.Kernels.Fields")],optimize);
        var ir=await File.ReadAllTextAsync(Path.ChangeExtension(build.LibraryPath,".codegen.ll"));
        var body=Regex.Match(ir,@"^define [^\n]* @sharpest_export_fields\(.*?^}",RegexOptions.Multiline|RegexOptions.Singleline).Value;
        Assert.Contains("llvm.vector.reduce.add.v4i32",body);
        Assert.DoesNotContain("phi %sharpest.variant",body);
        Assert.DoesNotContain("extractvalue",body);
        Assert.DoesNotContain("alloca ",body);
        var handle=NativeLibrary.Load(build.LibraryPath);
        try
        {
            var run=Marshal.GetDelegateForFunctionPointer<Kernel>(NativeLibrary.GetExport(handle,"fields"));
            foreach(var rounds in new[] { -1,0,1,7,8,15,16,31,32,33,257,4096 })
            foreach(var seed in new[] { int.MinValue,-17,0,7,int.MaxValue })
            {
                long total=0;
                for(long i=0;i<rounds;i++)
                {
                    var input=(seed+17*i)&65535;
                    total+=(input&15)==0 ? 31 : ((3*input+1)&65535)+3*((5*input+7)&65535);
                }
                Assert.Equal(rounds<0 ? -1 : (int)(total&65535),run(rounds,seed));
            }
        }
        finally { NativeLibrary.Free(handle); }
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Kernel(int rounds,int seed);
}

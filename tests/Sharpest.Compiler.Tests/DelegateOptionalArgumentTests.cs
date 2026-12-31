using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class DelegateOptionalArgumentTests
{
    private const string Attributes = "namespace Sharpest.CompilerServices{[System.AttributeUsage(System.AttributeTargets.ReturnValue)]public sealed class BorrowedFromAttribute(params string[] sources):System.Attribute{}}";
    private static string Source(string body, string declarations, string methods = "") =>
        "using System;using Sharpest.CompilerServices;public class Leaf{public int Value;}" + declarations +
        "static class Program{static int Mark(ref int trace,int digit){trace=trace*10+digit;return digit;}" + methods +
        "public static int Main(){" + body + "}}";
    private const string Digits = "delegate int Digits(int first=1,int second=2,int third=3);";
    private const string DigitLambda = "Digits callback=static(first,second,third)=>first*100+second*10+third;";
    private const string Generic = "delegate T Pick<T>(T input,bool take=true,T fallback=default(T))where T:unmanaged;";

    public static IEnumerable<object[]> Values()
    {
        yield return ["all", Source(DigitLambda + "return callback();", Digits), 123, 0];
        yield return ["trailing", Source(DigitLambda + "return callback(7);", Digits), 723, 0];
        yield return ["invoke_gap", Source(DigitLambda + "return callback.Invoke(third:7);", Digits), 127, 0];
        yield return ["named_order", Source(DigitLambda + "int trace=0;int result=callback(third:Mark(ref trace,1),first:Mark(ref trace,2));return trace==12?result:0;", Digits), 221, 0];
        yield return ["snapshot", Source(DigitLambda + "int n=4;return callback(third:n,first:(n=7));", Digits), 724, 0];
        yield return ["method_required", Source("Read callback=Read;return callback();", "delegate int Read(int input=7);", "static int Read(int value)=>value;"), 7, 0];
        yield return ["target_default", Source("Read callback=Read;return callback()*10+Read();", "delegate int Read(int input=7);", "static int Read(int value=3)=>value;"), 73, 0];
        yield return ["method_inference", Source("Read callback=Identity;return callback();", "delegate int Read(int input=7);", "static T Identity<T>(T value)=>value;"), 7, 0];
        yield return ["local_target", Source("static int Identity(int n)=>n;Read callback=Identity;return callback();", "delegate int Read(int input=7);"), 7, 0];
        yield return ["generic", Source("Pick<int> callback=static(input,take,fallback)=>take?input:fallback;return callback(7);", Generic), 7, 0];
        yield return ["generic_default", Source("Pick<char> callback=static(input,take,fallback)=>take?input:fallback;return callback('x',take:false);", Generic), 0, 0];
        yield return ["generic_forward", Source("Pick<int> callback=static(input,take,fallback)=>take?input:fallback;return Apply(callback,7);", Generic, "static T Apply<T>(Pick<T> callback,T value)where T:unmanaged=>callback(value);"), 7, 0];
        yield return ["generic_forward_default", Source("Pick<int> callback=static(input,take,fallback)=>take?input:fallback;return Apply(callback,7);", Generic, "static T Apply<T>(Pick<T> callback,T value)where T:unmanaged=>callback(value,take:false);"), 0, 0];
        yield return ["generic_null", Source("Read<Leaf> callback=static value=>value is null?7:0;return callback();", "delegate int Read<T>(T? item=null)where T:class;"), 7, 0];
        yield return ["generic_null_forward", Source("Read<int> callback=static value=>value is null?7:0;return Apply(callback);", "delegate int Read<T>(T? item=null)where T:unmanaged;", "static int Apply<T>(Read<T> callback)where T:unmanaged=>callback();"), 7, 0];
        yield return ["owner_generic", Source("Holder<int> holder=new(){Callback=static value=>value};return holder.Read();", "delegate T Zero<T>(T value=default)where T:unmanaged;struct Holder<T>where T:unmanaged{public Zero<T> Callback;public readonly T Read()=>Callback();}"), 0, 0];
        yield return ["in", Source("Read callback=static(in int value)=>value;return callback();", "delegate int Read(in int value=7);"), 7, 0];
        yield return ["ref_out", Source("Put callback=static(ref int value,out int saved,int next)=>{saved=value;value=next;};int n=3;callback(value:ref n,saved:out int old);return n*10+old;", "delegate void Put(ref int value,out int saved,int next=7);"), 73, 0];
        yield return ["nullable", Source("Read callback=static value=>value.HasValue?value.Value:0;return callback();", "delegate int Read(byte? item=7);"), 7, 0];
        yield return ["string", Source("Read callback=static value=>value==\"seven\"?5:0;return callback()+callback();", "delegate int Read(string item=\"seven\");"), 10, 0];
        yield return ["owned", Source("Read callback=static(value,increment)=>value.Value+increment;return callback(new(){Value=4});", "delegate int Read(Leaf item,int increment=3);"), 7, 1];
        yield return ["nullable_owned", Source("Read callback=static value=>value is null?7:0;return callback();", "delegate int Read(Leaf? item=null);"), 7, 0];
        yield return ["copy_default", Source("Read callback=static value=>value.Value+7;return callback();", "struct Pair{public int Value;}delegate int Read(Pair item=default);"), 7, 0];
        yield return ["enum", Source("Read callback=static value=>(int)value;return callback();", "enum Mode:byte{Seven=7}delegate int Read(Mode item=Mode.Seven);"), 7, 0];
        yield return ["declaration_scope", Source("int Token=3;Defaults.Read callback=static value=>value;return callback()+Token;", "static class Defaults{private const int Value=7;public delegate int Read(int item=Value);}"), 10, 0];
        yield return ["declaration_using", Source("Helpers.Read callback=static value=>value;return callback();", "namespace Choices{enum Mode{Seven=7}}namespace Helpers{using Choices;public delegate int Read(int item=(int)Mode.Seven);}"), 7, 0];
        yield return ["callback_snapshot", Source("Read callback=First;int value=callback(input:Change(ref callback));return value;", "delegate int Read(int input,int increment=3);", "static int First(int value,int n)=>value+n;static int Last(int value,int n)=>0;static int Change(ref Read callback){callback=Last;return 4;}"), 7, 0];
        yield return ["returned_callback", Source("return Factory()();", "delegate int Read(int input=7);", "static Read Factory()=>static value=>value;"), 7, 0];
        yield return ["borrowed_result", Source("Span<int> values=stackalloc int[]{3,7};View callback=static(input,start)=>input.Slice(start);return callback(values)[0];", "[return:BorrowedFrom(\"input\")]delegate ReadOnlySpan<int> View(ReadOnlySpan<int> input,int start=1);"), 7, 0];
    }

    [Theory]
    [MemberData(nameof(Values))]
    public void Defaults_match_csharp_and_resource_counts(string name, string source, int expected, int allocations)
    {
        _ = name;
        Assert.Equal(expected, CSharpDifferentialTests.ExecuteCSharp(source, Attributes));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(expected, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
    }

    public static IEnumerable<object[]> Native() => Values()
        .Where(row => (string)row[0] is "named_order" or "generic_forward_default" or "generic_null_forward" or "in" or "ref_out" or "owned" or "callback_snapshot" or "borrowed_result")
        .SelectMany(row => new[] { false, true }.Select(optimize => new object[] { row[0], row[1], row[2], optimize }));

    [WindowsTheory]
    [MemberData(nameof(Native))]
    public async Task Native_defaults_preserve_calling_conventions(string name, string source, int expected, bool optimize)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name + ".exe"), optimize);
        Assert.Equal(expected, (await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(5))).ExitCode);
    }

    [Theory]
    [InlineData("delegate int Read(ref int input=7);", "return 0;", "", "SHP3050")]
    [InlineData("delegate int Read(out int input=7);", "return 0;", "", "SHP3050")]
    [InlineData("delegate int Read(int input=7,int required);", "return 0;", "", "SHP3050")]
    [InlineData("delegate int Read(int input=Getter());", "return 0;", "static int Getter()=>7;", "SHP3032")]
    [InlineData("delegate int Read(byte input=256);", "return 0;", "", "SHP1004")]
    [InlineData("delegate T Read<T>(T input=default);", "return 0;", "", "SHP3005")]
    [InlineData("delegate T Read<T>(T input=default(T))where T:struct;", "return 0;", "", "SHP3005")]
    [InlineData("delegate int Read(Leaf input=default);", "return 0;", "", "SHP3005")]
    [InlineData("delegate int Read(string input=null);", "return 0;", "", "SHP1004")]
    [InlineData("delegate int Read(Span<int> input=default);", "return 0;", "", "SHP3005")]
    [InlineData("delegate int Read(int input,int other=7);", "Read callback=static(input,other)=>input+other;return callback();", "", "SHP1004")]
    [InlineData(Digits, DigitLambda + "return callback(third:7,first:1,first:2);", "", "SHP3049")]
    [InlineData(Digits, DigitLambda + "return callback(third:7,2);", "", "SHP3049")]
    [InlineData("delegate int Read(int input);", "Read callback=Read;return callback();", "static int Read(int input=7)=>input;", "SHP1004")]
    [InlineData("delegate int Read(Leaf input,int other=7);", "Read callback=static(input,other)=>input.Value;Leaf item=new(){Value=7};int n=callback(item);return item.Value+n;", "", "OWN2001")]
    [InlineData("[return:BorrowedFrom(\"input\")]delegate ref readonly int Read(in int input=7);", "Read callback=Read;ref readonly int value=ref callback();return value;", "static ref readonly int Read(in int value)=>ref value;", "SHP3010")]
    [InlineData("delegate int Read<T>(T input=7)where T:unmanaged;", "return 0;", "", "SHP1004")]
    [InlineData("delegate int Read(int input=7);", "Read callback=NoArgs;return callback();", "static int NoArgs()=>7;", "SHP3058")]
    public void Invalid_defaults_and_unsafe_omissions_are_rejected(string declarations, string body, string methods, string code)
    {
        var compilation = FrontendTests.Compile(Source(body, declarations, methods));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Fact]
    public void Omitted_and_explicit_arguments_produce_identical_llvm()
    {
        var omitted = FrontendTests.Compile(Source("Read callback=Identity;return callback();", "delegate int Read(int input=7);", "static int Identity(int input)=>input;"));
        var explicitCall = FrontendTests.Compile(Source("Read callback=Identity;return callback(7);", "delegate int Read(int input=7);", "static int Identity(int input)=>input;"));
        Assert.True(omitted.Success, string.Join("\n", omitted.Diagnostics));
        Assert.True(explicitCall.Success, string.Join("\n", explicitCall.Diagnostics));
        Assert.Equal(explicitCall.EmitLlvm(), omitted.EmitLlvm());
        var type = Assert.Single(omitted.Lir!.LayoutTypes.OfType<DelegateTypeSymbol>());
        Assert.Equal(8, TargetLayout.Get(type).Size);
    }
}

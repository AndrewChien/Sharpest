using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class InterfaceConstraintTests
{
    private const string ReadOnly = "[Sharpest.CompilerServices.ReadOnlyReceiver]";
    private const string AttributeDefinition = "namespace Sharpest.CompilerServices { public sealed class ReadOnlyReceiverAttribute : System.Attribute {} }";
    private static string Source(string body, string types, string methods = "") =>
        "using System;public class Leaf{public int Value;}static class Program{public static int Main(){"+body+"}"+methods+"}"+types;

    public static IEnumerable<object[]> Values()
    {
        const string read = "interface IRead{int Read();}";
        const string reader = "struct Item:IRead{public int Value;public int Read()=>Value;}";
        const string method = "static int Read<T>(ref T value) where T:IRead=>value.Read();";
        yield return ["struct","Item value=new(){Value=7};return Read(ref value);",read+reader,method,0];
        yield return ["class","Item value=new(){Value=7};return Read(ref value);",read+"class Item:IRead{public int Value;public int Read()=>Value;}",method,1];
        yield return ["readonly","Item value=new(7);return Read(in value);","interface IRead{"+ReadOnly+"int Read();}readonly struct Item:IRead{public readonly int Value;public Item(int value){Value=value;}public int Read()=>Value;}","static int Read<T>(in T value) where T:IRead=>value.Read();",0];
        yield return ["readonly-class","Item value=new(){Value=7};return Read(in value);","interface IRead{"+ReadOnly+"int Read();}class Item:IRead{public int Value;"+ReadOnly+"public int Read()=>Value;}","static int Read<T>(in T value) where T:class,IRead=>value.Read();",1];
        yield return ["stronger-receiver","Item value=new(7);return Read(ref value);",read+"readonly struct Item:IRead{public readonly int Value;public Item(int value){Value=value;}public int Read()=>Value;}",method,0];
        yield return ["two-interfaces","Item value=new(){Value=3};return Read(ref value);",read+"interface IAdd{void Add(int amount);}struct Item:IRead,IAdd{public int Value;public int Read()=>Value;public void Add(int amount){Value+=amount;}}","static int Read<T>(ref T value) where T:struct,IRead,IAdd{value.Add(4);return value.Read();}",0];
        yield return ["unmanaged-copy","Item value=new(){Value=7};return Read(value);",read+reader,"static int Read<T>(T value) where T:unmanaged,IRead{T copy=value;return value.Read()+copy.Read()-7;}",0];
        yield return ["inheritance","Item value=new(){Value=7};return Read(ref value);",read+"interface IChild:IRead{}struct Item:IChild{public int Value;public int Read()=>Value;}","static int Read<T>(ref T value) where T:IChild=>value.Read();",0];
        yield return ["diamond","Item value=new(){Value=7};return Read(ref value);",read+"interface ILeft:IRead{}interface IRight:IRead{}interface IBoth:ILeft,IRight{}struct Item:IBoth{public int Value;public int Read()=>Value;}","static int Read<T>(ref T value) where T:IBoth=>value.Read();",0];
        yield return ["marker-forward","Item value=new();return Read(value);","interface IMarker{}interface IChild:IMarker{}struct Item:IChild{}","static int Read<T>(T value) where T:IChild=>Forward(value);static int Forward<T>(T value) where T:IMarker=>7;",0];
        yield return ["generic-interface","Box<int> value=new(){Value=7};return Read<Box<int>,int>(ref value);","interface IGet<T>{T Get();}struct Box<T>:IGet<T> where T:unmanaged{public T Value;public T Get()=>Value;}","static T Read<C,T>(ref C value) where C:IGet<T> =>value.Get();",0];
        yield return ["generic-inheritance","Box<int> value=new(){Value=7};return Read<Box<int>,int>(ref value);","interface IGet<T>{T Get();}interface IChild<T>:IGet<T>{}struct Box<T>:IChild<T> where T:unmanaged{public T Value;public T Get()=>Value;}","static T Read<C,T>(ref C value) where C:IChild<T> =>value.Get();",0];
        yield return ["generic-owner","Holder<Item> value=new(){Value=new(){Value=7}};return value.Read();",read+reader+"struct Holder<T> where T:IRead{public T Value;public int Read()=>Value.Read();}","",0];
        yield return ["owned-replace","Slot<Leaf> slot=new(){Value=new(){Value=3}};Leaf old=Replace<Slot<Leaf>,Leaf>(ref slot,new(){Value=7});return slot.Value.Value;","interface IReplace<T>{T Replace(T next);}struct Slot<T>:IReplace<T>{public T Value;public T Replace(T next){T old=Value;Value=next;return old;}}","static V Replace<C,V>(ref C value,V next) where C:IReplace<V> =>value.Replace(next);",2];
        yield return ["generic-out","Converter value=new();char[] input={'7'};int result;Read<Converter,int>(ref value,input,out result);return result;","interface IConverter<T>{bool Convert(ReadOnlySpan<char> input,out T value);}struct Converter:IConverter<int>{public bool Convert(ReadOnlySpan<char> input,out int value){value=input[0]=='7'?7:0;return value==7;}}","static bool Read<C,V>(ref C value,ReadOnlySpan<char> input,out V result) where C:IConverter<V> =>value.Convert(input,out result);",1];
        yield return ["two-arguments","Converter value=new();return Convert<Converter,char,int>(ref value,'7');","interface IConvert<A,B>{B Convert(A input);}struct Converter:IConvert<char,int>{public int Convert(char input)=>input=='7'?7:0;}","static B Convert<C,A,B>(ref C value,A input) where C:IConvert<A,B> =>value.Convert(input);",0];
        yield return ["method-on-generic-owner","Item value=new(){Value=7};return Api<IReadMarker>.Read(ref value);",read+"interface IMarker{}struct IReadMarker:IMarker{}"+reader+"static class Api<U> where U:IMarker{public static int Read<T>(ref T value) where T:IRead=>value.Read();}","",0];
        yield return ["direct-call","Item value=new(){Value=7};return value.Read();",read+reader,"",0];
        yield return ["ref-argument","Item value=new();int result=3;Read(ref value,ref result);return result;","interface IAdd{void Add(ref int value);}struct Item:IAdd{public void Add(ref int value){value+=4;}}","static void Read<T>(ref T value,ref int result) where T:IAdd=>value.Add(ref result);",0];
        yield return ["forward-constraint","Item value=new();return Read<Item,Tag>(ref value);","interface ITag{}interface IUse<U> where U:ITag{int Read();}struct Tag:ITag{}struct Item:IUse<Tag>{public int Read()=>7;}","static int Read<C,U>(ref C value) where C:IUse<U> where U:ITag=>value.Read();",0];
        yield return ["recursive-constraint","Item value=new();return Read(ref value);","interface IRead<T> where T:IRead<T>{int Read();}struct Item:IRead<Item>{public int Read()=>7;}","static int Read<T>(ref T value) where T:IRead<T> =>value.Read();",0];
        yield return ["derived-member","Item value=new();return Read(ref value);","interface IBase{int Read();}interface IChild:IBase{new int Read();}struct Item:IChild{public int Read()=>7;}","static int Read<T>(ref T value) where T:IChild=>value.Read();",0];
    }

    [Theory] [MemberData(nameof(Values))]
    public void Values_match_csharp_and_hir(string name,string body,string types,string methods,int allocations)
    {
        _=name;var source=Source(body,types,methods);
        Assert.Equal(7,CSharpDifferentialTests.ExecuteCSharp(source+AttributeDefinition));
        var compilation=FrontendTests.Compile(source);Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var result=compilation.InterpretWithResources();Assert.Equal(7,result.ExitCode);
        Assert.Equal(allocations,result.AllocationCount);Assert.Equal(allocations,result.DropCount);
        Assert.DoesNotContain(compilation.Hir!.Types,t=>t.IsInterface);
        Assert.DoesNotContain(compilation.Hir.Functions,f=>f.Symbol.Id<0);
        compilation.EmitLlvm();
    }

    public static IEnumerable<object[]> NativeValues()=>Values().SelectMany(c=>new[]{c.Append(false).ToArray(),c.Append(true).ToArray()});
    [WindowsTheory] [MemberData(nameof(NativeValues))]
    public async Task Native_values(string name,string body,string types,string methods,int allocations,bool optimize)
    {
        _=allocations;var compilation=FrontendTests.Compile(Source(body,types,methods));Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        using var directory=new TestDirectory();var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,name+".exe"),optimize);
        Assert.Equal(7,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }

    [Theory]
    [InlineData("interface I{int Read();}struct Item:I{}","SHP3041")]
    [InlineData("interface I{int Read();}struct Item:I{int Read()=>7;}","SHP3041")]
    [InlineData("interface I{int Read();}struct Item:I{internal int Read()=>7;}","SHP3041")]
    [InlineData("interface I{int Read();}struct Item:I{public static int Read()=>7;}","SHP3041")]
    [InlineData("interface I{int Read();}struct Item:I{public bool Read()=>true;}","SHP3041")]
    [InlineData("interface I{int Read(ref int x);}struct Item:I{public int Read(int x)=>x;}","SHP3041")]
    [InlineData("interface I{int Read(out int x);}struct Item:I{public int Read(ref int x)=>x;}","SHP3041")]
    [InlineData("interface I{[Sharpest.CompilerServices.ReadOnlyReceiver]int Read();}struct Item:I{public int Read()=>7;}","SHP3041")]
    [InlineData("interface I:J{}interface J:I{}","SHP3040")]
    [InlineData("interface I<T>:I<System.Collections.Generic.List<T>>{}","SHP3039")]
    [InlineData("interface I{}struct Item:I,I{}","SHP3040")]
    [InlineData("interface I{}static class Item:I{}","SHP3040")]
    [InlineData("interface I{int Read()=>7;}","SHP0002")]
    [InlineData("interface I{static abstract int Read();}","SHP0002")]
    [InlineData("interface I{T Read<T>();}","SHP0002")]
    [InlineData("interface I{int Value{get;set;}}","SHP0002")]
    [InlineData("interface I{ref int Read();}","SHP3040")]
    [InlineData("interface I{ReadOnlySpan<int> Read();}","SHP3040")]
    [InlineData("interface I{}class Item{public I Value;}","SHP3040")]
    public void Invalid_declarations_are_rejected_even_when_unused(string types,string code)
    {
        var compilation=FrontendTests.Compile(Source("return 0;",types));Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,d=>d.Code==code);
    }

    [Theory]
    [InlineData("Item value=new();return Read(ref value);","interface I{int Read();}struct Item{public int Read()=>7;}","static int Read<T>(ref T value) where T:I=>value.Read();","SHP3038")]
    [InlineData("Item value=new();return Read(ref value);","interface I<T>{T Read();}struct Item:I<int>{public int Read()=>7;}","static int Read<T>(ref T value) where T:I<bool> =>value.Read()?7:0;","SHP3038")]
    [InlineData("return 0;","interface I{int Read();}","static int Read<T>(ref T value)=>Next(ref value);static int Next<T>(ref T value) where T:I=>value.Read();","SHP3038")]
    [InlineData("return 0;","interface I{}","static T Bad<T>(T value) where T:I{T saved=value;return value;}","OWN2001")]
    [InlineData("return 0;","interface I{}","static T Bad<T>(T value) where T:struct,I{T saved=value;return value;}","OWN2001")]
    [InlineData("return 0;","interface I{}","static T Bad<T>() where T:I=>default;","SHP3005")]
    [InlineData("return 0;","interface I{int Read();}","static int Bad<T>(in T value) where T:I=>value.Read();","SHP3006")]
    [InlineData("return 0;","interface I{}","static T Bad<T>(T value) where T:I,I=>value;","SHP3038")]
    [InlineData("return 0;","interface I{}","static T Bad<T>(T value) where T:I,class=>value;","SHP3038")]
    [InlineData("return 0;","interface I{}interface J{int Read();}interface K{int Read();}","static int Bad<T>(ref T value) where T:J,K=>value.Read();","SHP3042")]
    [InlineData("return 0;","interface I{}","static int Bad(I value)=>0;","SHP3040")]
    public void Invalid_constraints_and_templates_are_rejected(string body,string types,string methods,string code)
    {
        var compilation=FrontendTests.Compile(Source(body,types,methods));Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,d=>d.Code==code);
    }

    [Fact]
    public void Interface_identities_are_nominal_and_constructed_arguments_are_preserved()
    {
        var source=Source("return 7;","interface I<T>{T Read();}struct Item:I<int>{public int Read()=>7;}");
        var compilation=FrontendTests.Compile(source);Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var item=Assert.Single(compilation.Hir!.Types,t=>t.FullName=="Item");var contract=Assert.Single(item.Interfaces);
        Assert.True(contract.IsInterface);Assert.Equal("I<int>",contract.FullName);Assert.Same(TypeSymbol.Int,Assert.Single(contract.TypeArguments));
        Assert.Throws<ArgumentException>(()=>TargetLayout.Get(contract));Assert.Throws<ArgumentException>(()=>TargetLayout.GetObjectPayload(contract));
    }

    [Fact]
    public void Imported_interface_constraints_use_the_declaration_context()
    {
        var compilation=Compilation.Create(new SourceFile("library.sp","namespace Library{public interface I<T>{T Read();}public struct Item:I<int>{public int Read()=>7;}}"),
            new SourceFile("main.sp","using Library;static class Program{static int Main(){Item value=new();return Read<Item,int>(ref value);}static T Read<C,T>(ref C value) where C:I<T> =>value.Read();}"));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));Assert.Equal(7,compilation.Interpret());
    }

    internal static IEnumerable<(string Source,string[] Events)> ResourceTraces()
    {
        yield return (Source("Item value=new(){Value=7};return Read(ref value);","interface I{int Read();}class Item:I{public int Value;public int Read()=>Value;}","static int Read<T>(ref T value) where T:I=>value.Read();"),["a1:4","d1"]);
        yield return (Source("Slot<Leaf> value=new(){Value=new(){Value=3}};Leaf old=Replace<Slot<Leaf>,Leaf>(ref value,new(){Value=7});return value.Value.Value;","interface I<T>{T Replace(T next);}struct Slot<T>:I<T>{public T Value;public T Replace(T next){T old=Value;Value=next;return old;}}","static V Replace<C,V>(ref C value,V next) where C:I<V> =>value.Replace(next);"),["a1:4","a2:4","d1","d2"]);
    }
}

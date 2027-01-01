using System.Runtime.InteropServices;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class DelegateTests
{
    private static string Source(string body, string helpers = "") => """
        using System;
        using System.Collections.Generic;
        using System.Runtime.CompilerServices;
        public delegate int Unary(int value);
        public delegate int Binary(int left,int right);
        public delegate void Mutate(ref int value);
        public delegate void Produce(out Leaf value);
        public delegate int Read(in Leaf value);
        public class Leaf{public int Value;}
        public struct Holder{public Unary Callback;public int Reads;public Unary Getter{get{Reads++;return Callback;}}}
        static class Program{
        static int Plus(int value)=>value+3;
        static int Double(int value)=>value*2;
        static int Combine(int left,int right)=>left*10+right;
        """ + helpers + "public static int Main(){" + body + "}}";

    public static IEnumerable<object[]> Values()
    {
        yield return ["method_group", "Unary callback=Plus;return callback(4);", "", 0];
        yield return ["qualified", "Unary callback=Program.Plus;return callback.Invoke(value:4);", "", 0];
        yield return ["simple_lambda", "Unary callback=value=>value+3;return callback(4);", "", 0];
        yield return ["static_lambda", "Func<int,int> callback=static (int value)=>value+3;return callback(4);", "", 0];
        yield return ["block_lambda", "Unary callback=(int value)=>{int next=value+1;return next+2;};return callback(4);", "", 0];
        yield return ["parameters", "return Apply(static value=>value+3,4);", "static int Apply(Unary callback,int value)=>callback(value);", 0];
        yield return ["return", "return Select(true)(4);", "static Unary Select(bool first)=>first?Plus:Double;", 0];
        yield return ["array", "Unary[] callbacks={Plus,Double};return callbacks[0](4);", "", 1];
        yield return ["list", "List<Unary> callbacks=new(1){Plus};callbacks.AddRange(callbacks);return callbacks[1](4);", "", 1];
        yield return ["field", "Holder holder=new(){Callback=Plus};return holder.Callback(4);", "", 0];
        yield return ["tuple_alias", "(Unary map,int n) input=(Plus,4);return input.map(input.n);", "", 0];
        yield return ["tuple_position", "(Unary map,int n) input=(Plus,4);return input.Item1(input.Item2);", "", 0];
        yield return ["copy", "Unary first=Plus;Unary second=first;first=Double;return second(4);", "", 0];
        yield return ["construction", "Unary callback=new Unary(Plus);Unary copy=new(callback);return copy(4);", "", 0];
        yield return ["action_ref", "int value=6;Mutate callback=(ref int item)=>item++;callback(ref value);return value;", "", 0];
        yield return ["action", "Leaf value=new(){Value=6};Action<Leaf> callback=static item=>item.Value++;callback(value);return 7;", "", 1];
        yield return ["owned_return", "Produce callback=Create;callback(out Leaf value);return value.Value;", "static void Create(out Leaf value){value=new(){Value=7};}", 1];
        yield return ["readonly", "Leaf value=new(){Value=7};Read callback=ReadLeaf;return callback(in value);", "static int ReadLeaf(in Leaf value)=>value.Value;", 1];
        yield return ["named_order", "int trace=0;Binary callback=Combine;int value=callback(right:Next(ref trace),left:Next(ref trace));return value==21&&trace==2?7:0;", "static int Next(ref int trace){trace++;return trace;}", 0];
        yield return ["callee_snapshot", "Unary callback=Plus;return callback(Change(ref callback));", "static int Change(ref Unary callback){callback=Double;return 4;}", 0];
        yield return ["nullable", "Unary? callback=null;callback=Plus;return callback.Value(4);", "", 0];
        yield return ["nullable_array", "Unary?[] callbacks=new Unary?[2];callbacks[1]=Plus;return !callbacks[0].HasValue?callbacks[1].Value(4):0;", "", 1];
        yield return ["coalesce", "Unary? callback=null;return (callback??Plus)(4);", "", 0];
        yield return ["builtin_action", "Action callback=static ()=>Touch();callback();return 7;", "static void Touch(){}", 0];
        yield return ["generic_method", "Func<int,int> callback=Identity<int>;return callback(7);", "static T Identity<T>(T value)=>value;", 0];
        yield return ["generic_lambda", "return Apply(7);", "static T Apply<T>(T value){Func<T,T> callback=static item=>item;return callback(value);}", 0];
        yield return ["nested_lambda", "Func<int,Func<int,int>> factory=static ignored=>static value=>value+3;return factory(0)(4);", "", 0];
        yield return ["nested_declaration", "Local callback=Plus;return callback(4);", "private delegate int Local(int value);", 0];
        yield return ["span", "ReadOnlySpan<int> values=[7];Func<ReadOnlySpan<int>,int> callback=static items=>items[0];return callback(values);", "", 0];
        yield return ["owned_value_return", "Func<Leaf> callback=static ()=>new Leaf(){Value=7};Leaf value=callback();return value.Value;", "", 1];
        yield return ["static_property", "return Program.Callback(4)+Callback(0)-3;", "static Unary Callback=>Plus;", 0];
        yield return ["instance_property", "Holder value=new(){Callback=Plus,Reads=0};int result=value.Getter(4);return value.Reads==1?result:0;", "", 0];
    }

    [Theory]
    [MemberData(nameof(Values))]
    public void Values_and_target_allocations_match(string name, string body, string helpers, int allocations)
    {
        _ = name;
        var source = Source(body, helpers);
        var csharp = source.Replace("callback.Value", "callback!").Replace("callbacks[1].Value", "callbacks[1]!")
            .Replace("callbacks[0].HasValue", "(callbacks[0] is not null)");
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(csharp, languageVersion: LanguageVersion.CSharp13));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
    }

    public static IEnumerable<object[]> Native() => Values()
        .Where(row => (string)row[0] is "method_group" or "static_lambda" or "array" or "field" or "action_ref" or "owned_return" or "readonly" or "named_order" or "callee_snapshot" or "nullable_array" or "generic_lambda" or "nested_lambda" or "span" or "owned_value_return" or "instance_property")
        .SelectMany(row => new[] { false, true }.Select(optimize => new object[] { row[0], Source((string)row[1], (string)row[2]), optimize }));

    [WindowsTheory]
    [MemberData(nameof(Native))]
    public async Task Native_callbacks_obey_signature_and_ownership(string name, string source, bool optimize)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name + ".exe"), optimize);
        Assert.Equal(7, (await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(5))).ExitCode);
    }

    [Theory]
    [InlineData("int offset=3;Unary callback=value=>value+offset;return 0;", "")]
    [InlineData("int offset=3;Unary callback=static value=>value+offset;return 0;", "")]
    [InlineData("Unary first=Plus;Unary callback=value=>first(value);return 0;", "")]
    [InlineData("Unary callback=value=>value+true;return 0;", "")]
    [InlineData("Unary callback=(value,other)=>value;return 0;", "")]
    [InlineData("Unary callback=(byte value)=>value;return 0;", "")]
    [InlineData("Unary callback=Combine;return 0;", "")]
    [InlineData("Unary callback=default;return 0;", "")]
    [InlineData("Unary callback=null;return 0;", "")]
    [InlineData("Unary callback;return callback(4);", "")]
    [InlineData("Unary callback=Plus;return callback(true);", "")]
    [InlineData("Unary callback=Plus;return callback(other:4);", "")]
    [InlineData("Unary[] callbacks=new Unary[1];return 0;", "")]
    [InlineData("Unary callback=Plus;callback+=Double;return 0;", "")]
    [InlineData("return 0;", "delegate ref int Bad(ref int value);")]
    [InlineData("return 0;", "delegate ReadOnlySpan<int> Bad(ReadOnlySpan<int> value);")]
    [InlineData("var callback=value=>value+3;return 0;", "")]
    [InlineData("Action callback=()=>7;return 0;", "")]
    [InlineData("Leaf value=new(){Value=7};Func<int> callback=()=>value.Value;return 0;", "")]
    [InlineData("Leaf value=new(){Value=7};Action<Leaf> callback=static item=>item.Value++;callback(value);return value.Value;", "")]
    [InlineData("int value=7;Pair callback=(ref int left,ref int right)=>left+=right;callback(ref value,ref value);return 0;", "delegate void Pair(ref int left,ref int right);")]
    [InlineData("Unary callback=Plus;Unary other=value=>{callback=Double;return value;};return 0;", "")]
    [InlineData("Unary callback=Make(3);return 0;", "static Unary Make(int offset)=>value=>value+offset;")]
    [InlineData("Action<int[]> callback=(params int[] values=null)=>Touch();return 0;", "static void Touch(){}")]
    public void Invalid_signatures_captures_defaults_and_multicast_are_rejected(string body, string helpers)
    {
        var compilation = FrontendTests.Compile(Source(body, helpers));
        Assert.False(compilation.Success);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("this.Offset")]
    [InlineData("Offset")]
    public void Instance_receiver_capture_is_rejected(string capture)
    {
        var source = "delegate int Unary(int value);public struct Capturer{public int Offset;public Unary Make()=>value=>value+" + capture + ";}static class Program{static int Main()=>0;}";
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Fact]
    public void Callback_and_optional_callback_use_one_pointer()
    {
        var compilation = FrontendTests.Compile(Source("Unary callback=Plus;Unary? optional=callback;return optional.Value(4);"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var types = compilation.Lir!.LayoutTypes;
        var callback = Assert.Single(types.OfType<DelegateTypeSymbol>(), t => t.FullName == "Unary");
        Assert.Equal(8, TargetLayout.Get(callback).Size);
        Assert.Equal(8, TargetLayout.Get(Assert.Single(types.OfType<VariantTypeSymbol>(), t => t.ValueType == callback)).Size);
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Native_callbacks_only_allocate_and_release_the_owned_payload(bool optimize)
    {
        var source = Source("Func<Leaf> create=static ()=>new Leaf(){Value=7};Leaf value=create();Read read=ReadLeaf;int result=read(in value);Action<Leaf> consume=static item=>item.Value++;consume(value);return result;",
            "static int ReadLeaf(in Leaf value)=>value.Value;");
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var ir = OwnerNativeTests.Instrument(compilation.EmitLibraryLlvm([new("run", compilation.Hir!.EntryPoint!.FullName)]));
        using var directory = new TestDirectory();
        var objectPath = Path.Combine(directory.Path, "observed.obj");
        var libraryPath = Path.Combine(directory.Path, "observed.dll");
        NativeLlvm.EmitObject(ir, objectPath, optimize, compilation.Lir!.LayoutTypes);
        var toolchain = NativeToolchain.Discover();
        var startup = NativeCpuStartup.Emit(objectPath, library: true, optimize);
        var arguments = new List<string> { "/nologo", "/machine:x64", "/dll", startup is null ? "/noentry" : "/entry:sharpest_dll_entry", "/nodefaultlib", $"/out:{libraryPath}", objectPath,
            toolchain.Kernel32Path, toolchain.ResolveRuntimeLibrary(), toolchain.ResolveMemoryLibrary(), "/export:run=sharpest_export_run", "/export:set_observer=sharpest_test_set_observer" };
        if (startup is not null) arguments.Add(startup);
        var link = await ProcessRunner.RunAsync(toolchain.LinkerPath, arguments);
        Assert.True(link.ExitCode == 0, link.StandardOutput + link.StandardError);
        var events = new List<(int Kind, nint Pointer, ulong Size)>();
        Observer observer = (kind, pointer, size) => events.Add((kind, pointer, size));
        var handle = NativeLibrary.Load(libraryPath);
        try
        {
            Marshal.GetDelegateForFunctionPointer<SetObserver>(NativeLibrary.GetExport(handle, "set_observer"))(Marshal.GetFunctionPointerForDelegate(observer));
            Assert.Equal(7, Marshal.GetDelegateForFunctionPointer<Run>(NativeLibrary.GetExport(handle, "run"))());
            Assert.Equal(2, events.Count);
            Assert.Equal(0, events[0].Kind);
            Assert.NotEqual(0, events[0].Pointer);
            Assert.Equal(4UL, events[0].Size);
            Assert.Equal((1, events[0].Pointer, 1UL), events[1]);
        }
        finally { NativeLibrary.Free(handle); GC.KeepAlive(observer); }
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void Observer(int kind, nint pointer, ulong size);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void SetObserver(nint callback);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Run();
}

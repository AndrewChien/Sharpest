using System.Reflection;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ArrayStaticCopyTests
{
    private static string Source(string body, string methods = "", string types = "", string imports = "using System;") =>
        imports + "class Leaf{public int Key;}" + types + "static class Program{static int Main(){" + body + "}" + methods + "}";
    private static object[] Case(string name, string body, int allocations = 2, string methods = "", string types = "", string imports = "using System;") =>
        [name, Source(body, methods, types, imports), allocations];

    public static IEnumerable<object[]> Values()
    {
        foreach (var type in new[] { "byte", "char", "int", "long", "ulong", "float", "double" })
            yield return Case(type, $$"""{{type}}[] from={({{type}})1,({{type}})7,({{type}})9};{{type}}[] to={({{type}})8,({{type}})8,({{type}})8,({{type}})8};Array.Copy(from,to,2);return to[0]==1&&to[1]==7&&to[2]==8&&to[3]==8&&from[1]==7?7:0;""");
        yield return Case("range", "int[] from={1,2,7,9};int[] to={8,8,8,8,8};Array.Copy(from,1,to,2,2);return to[0]==8&&to[1]==8&&to[2]==2&&to[3]==7&&to[4]==8?7:0;");
        yield return Case("self_forward", "int[] data={1,2,3,7};Array.Copy(data,0,data,1,3);return data[0]==1&&data[1]==1&&data[2]==2&&data[3]==3?7:0;", 1);
        yield return Case("self_backward", "int[] data={1,2,3,7};Array.Copy(data,1,data,0,3);return data[0]==2&&data[1]==3&&data[2]==7&&data[3]==7?7:0;", 1);
        yield return Case("self_exact", "int[] data={1,7};Array.Copy(data,data,2);Array.Copy(data,0,data,0,2);return data[0]==1&&data[1]==7?7:0;", 1);
        yield return Case("self_named_target_first", "int[] data={1,2,3,7};Array.Copy(destinationArray:data,length:3,sourceArray:(data),sourceIndex:0,destinationIndex:1);return data[0]==1&&data[1]==1&&data[2]==2&&data[3]==3?7:0;", 1);
        yield return Case("self_shared_length", "int[] data={1,2,3,7};Array.Copy(data,0,data,1,Size(in data)-1);return data[3]==3?7:0;", 1, "static int Size(in int[] data)=>data.Length;");
        yield return Case("self_field", "Box box=new(){Data=new int[]{1,2,3,7}};Array.Copy(box.Data,0,box.Data,1,3);return box.Data[1]==1&&box.Data[3]==3?7:0;", 2, types: "class Box{public int[] Data;}");
        yield return Case("sibling_fields", "Box box=new(){From=new int[]{1,7},To=new int[3]};Array.Copy(box.From,0,box.To,1,2);return box.From[1]==7&&box.To[0]==0&&box.To[2]==7?7:0;", 3, types: "class Box{public int[] From;public int[] To;}");
        yield return Case("self_ref_parameter", "int[] data={1,2,3,7};Shift(ref data);return data[3]==3?7:0;", 1, "static void Shift(ref int[] data)=>Array.Copy(data,0,data,1,3);");
        yield return Case("wide_copy", "Row[] from={new(){Key=7,A=11,B=13,C=17,D=19}};Row[] to=new Row[2];Array.Copy(from,0,to,1,1);to[1].Key=99;return from[0].Key==7&&to[1].D==19&&to[0].D==0?7:0;", types: "struct Row{public long Key,A,B,C,D;}");
        yield return Case("nullable_niche", "bool?[] from={true,null,false};bool?[] to={false,true,true,true};Array.Copy(from,to,3);return to[0].Value&&to[1] is null&&!to[2].Value&&to[3].Value?7:0;");
        yield return Case("enum", "Code[] from={Code.Low,Code.High};Code[] to=new Code[2];Array.Copy(from,to,2);return to[0]==Code.Low&&to[1]==Code.High?7:0;", types: "enum Code:long{Low=-9,High=0x100000007}");
        yield return Case("tuple", "(int Key,bool Active)[] from={(7,true)};(int,bool)[] to=new (int,bool)[1];Array.Copy(from,to,1);return to[0].Item1==7&&to[0].Item2?7:0;");
        yield return Case("renamed_nullable_tuple", "(int Key,bool Active)?[] from={null,(7,true)};(int Id,bool Enabled)?[] to=new (int,bool)?[2];Array.Copy(from,to,2);return to[0] is null&&to[1].Value.Id==7&&to[1].Value.Enabled?7:0;");
        yield return Case("generic_tuple_identity", "(int Key,bool Active)[] from={(7,true)};(int Id,bool Enabled)[] to=new (int,bool)[1];Transfer(in from,ref to);return to[0].Id==7&&to[0].Enabled?7:0;", methods: "static void Transfer<T>(in T[] from,ref T[] to)where T:unmanaged=>Array.Copy(from,to,1);");
        yield return Case("delegate_no_default", "Func<int>[] from={static()=>7};Func<int>[] to={static()=>1};Array.Copy(from,to,1);return to[0]();");
        yield return Case("required_delegate_field", "Row[] from={new(){Read=static()=>7}};Row[] to={new(){Read=static()=>1}};Array.Copy(from,to,1);return to[0].Read();", types: "struct Row{public Func<int> Read;}");
        yield return Case("zero_size", "Unit[] from=new Unit[3];Unit[] to=new Unit[5];Array.Copy(from,to,3);Array.Copy(from,3,to,5,0);Array.Copy(to,0,to,1,4);return from.Length==3&&to.Length==5?7:0;", 0, types: "struct Unit{}");
        yield return Case("empty", "int[] from=Array.Empty<int>();int[] to=Array.Empty<int>();Array.Copy(from,to,0);Array.Copy(from,0,to,0,0);Array.Copy(from,from,0);return 7;", 0);
        yield return Case("zero_at_end", "int[] from={7};int[] to={9};Array.Copy(from,1,to,1,0);return from[0]==7&&to[0]==9?7:0;");
        yield return Case("readonly_generic", "short[] from={1,7};short[] to=new short[2];ref readonly short[] read=ref from;Transfer(in read,ref to);return to[1];", methods: "static void Transfer<T>(in T[] from,ref T[] to)where T:unmanaged=>Array.Copy(from,to,from.Length);");
        yield return Case("shared_source", "int[] from={7};int[] to={0};ReadOnlySpan<int> read=from;Array.Copy(from,to,1);return read[0]==7&&to[0]==7?7:0;");
        yield return Case("temporary_source", "int[] to=new int[1];Array.Copy(Make(),to,1);return to[0];", methods: "static int[] Make()=>new int[]{7};");
        yield return Case("temporary_target", "int[] from={7};Array.Copy(from,new int[1],1);return from[0];");
        yield return Case("scalar_snapshot", "int[] from={1,7,9};int[] to=new int[3];int offset=1;Array.Copy(sourceArray:from,sourceIndex:offset,destinationArray:to,destinationIndex:offset=2,length:1);return offset==2&&to[2]==7&&to[1]==0?7:0;");
        yield return Case("mutation_before_source", "int[] from={1};int[] to={0};Array.Copy(length:Change(ref from),sourceArray:from,destinationArray:to);return to[0];", methods: "static int Change(ref int[] data){data[0]=7;return 1;}");
        yield return Case("queries_after_target", "int[] from={1,7};int[] to=new int[3];Array.Copy(destinationArray:to,sourceArray:from,length:Size(in from),sourceIndex:0,destinationIndex:Size(in to)-2);return to[0]==0&&to[1]==1&&to[2]==7?7:0;", methods: "static int Size(in int[] data)=>data.Length;");
        const string trace = "static ref int[] Once(ref int[] data,ref int trace,int digit){trace=trace*10+digit;return ref data;}static int Arg(ref int trace,int digit,int value){trace=trace*10+digit;return value;}";
        yield return Case("named_order_once", "int[] from={1,7};int[] to=new int[3];int trace=0;Array.Copy(destinationIndex:Arg(ref trace,1,1),destinationArray:Once(ref to,ref trace,2),length:Arg(ref trace,3,2),sourceArray:Once(ref from,ref trace,4),sourceIndex:Arg(ref trace,5,0));return trace==12345&&to[2]==7?7:0;", methods: trace);
        yield return Case("empty_order_once", "int[] from=Array.Empty<int>();int[] to=Array.Empty<int>();int trace=0;Array.Copy(destinationArray:Once(ref to,ref trace,2),length:Arg(ref trace,3,0),sourceArray:Once(ref from,ref trace,1));return trace==231?7:0;", 0, trace);
        yield return Case("use_and_move_after", "int[] from={7};int[] to={0};Array.Copy(from,to,1);from[0]=3;to[0]++;int[] moved=to;return from[0]==3&&moved[0]==8?7:0;");
        yield return Case("alias", "int[] from={7};int[] to={0};A.Copy(from,to,1);return to[0];", imports: "using A=System.Array;");
        yield return Case("static_import", "int[] from={7};int[] to={0};Copy(from,to,1);return to[0];", imports: "using static System.Array;");
        yield return Case("source_shadow", "int[] from={1};int[] to={0};return Array.Copy(from,to,1);", types: "static class Array{public static int Copy<T>(T[] from,T[] to,int length)=>7;}");
    }

    [Theory] [MemberData(nameof(Values))]
    public void Copy_matches_csharp_without_allocating_transfer_storage(string name, string source, int allocations)
    {
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, $"{name}: {string.Join("\n", compilation.Diagnostics)}");
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
        Assert.Equal(0, result.ReallocationCount);
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("Array.Copy(from,to,Touch(ref from));", "OWN2002")]
    [InlineData("Array.Copy(from,to,Touch(ref to));", "OWN2002")]
    [InlineData("Array.Copy(destinationArray:to,sourceArray:Mutate(ref to),length:1);", "OWN2002")]
    [InlineData("ref int item=ref from[0];Array.Copy(from,to,1);item=3;", "OWN2002")]
    [InlineData("ReadOnlySpan<int> read=to;Array.Copy(from,to,1);return read[0];", "OWN2002")]
    [InlineData("ref int[] alias=ref from;Array.Copy(from,alias,1);return alias[0];", "OWN2002")]
    [InlineData("Array.Copy(Mutate(ref from),from,1);", "OWN2002")]
    [InlineData("Array.Copy(from,0,from,Touch(ref from),0);", "OWN2002")]
    [InlineData("int[] moved=from;Array.Copy(from,to,1);", "OWN2001")]
    [InlineData("int[] moved=to;Array.Copy(from,to,1);", "OWN2001")]
    [InlineData("Action<int[],int[],int> transfer=Array.Copy;", "SHP3058")]
    [InlineData("Array.Copy<int>(from,to,1);", "SHP1004")]
    public void Borrowing_movement_and_method_group_boundaries_are_checked(string body, string code)
    {
        var compilation = FrontendTests.Compile(Source("int[] from={7};int[] to={0};" + body + "return 0;",
            "static int Touch(ref int[] data){data[0]=3;return 0;}static ref int[] Mutate(ref int[] data){data[0]=3;return ref data;}"));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
    }

    [Theory]
    [InlineData("Leaf[] from=Array.Empty<Leaf>();Leaf[] to=Array.Empty<Leaf>();Array.Copy(from,to,0);return 0;", "", "SHP3057")]
    [InlineData("return 0;", "static void Bad<T>(T[] from,T[] to)=>Array.Copy(from,to,0);", "SHP3057")]
    [InlineData("return 0;", "static void Bad(in int[] from,in int[] to)=>Array.Copy(from,to,0);", "SHP3006")]
    public void Owning_unproven_or_readonly_targets_are_rejected(string body, string methods, string code)
    {
        var compilation = FrontendTests.Compile(Source(body, methods));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
    }

    [Theory]
    [InlineData("Array.Copy(from,to);")]
    [InlineData("Array.Copy(from,0,to,0);")]
    [InlineData("Array.Copy(source:from,destination:to,length:1);")]
    [InlineData("Array.Copy(from,ref to,1);")]
    [InlineData("Array.Copy(from,to,1L);")]
    [InlineData("long[] target=new long[1];Array.Copy(from,target,1);")]
    [InlineData("(long Key,bool Active)[] a={(7,true)};(int Key,bool Active)[] b=new (int,bool)[1];Array.Copy(a,b,1);")]
    [InlineData("Array.Copy(from,null,0);")]
    [InlineData("int result=Array.Copy(from,to,1);")]
    public void Invalid_call_shapes_and_unsupported_array_conversions_are_rejected(string body) =>
        Assert.False(FrontendTests.Compile(Source("int[] from={7};int[] to={0};" + body + "return 0;")).Success);

    [Theory]
    [InlineData("Array.Copy(from,to,-1);")]
    [InlineData("Array.Copy(from,to,2);")]
    [InlineData("Array.Copy(from,-1,to,0,0);")]
    [InlineData("Array.Copy(from,0,to,-1,0);")]
    [InlineData("Array.Copy(from,2,to,0,0);")]
    [InlineData("Array.Copy(from,0,to,2,0);")]
    [InlineData("Array.Copy(from,1,to,0,1);")]
    [InlineData("Array.Copy(from,0,to,1,1);")]
    [InlineData("Array.Copy(from,int.MaxValue,to,0,0);")]
    [InlineData("Array.Copy(from,0,to,0,int.MaxValue);")]
    [InlineData("Array.Copy(from,0,from,2,0);")]
    public void Ranges_are_checked_even_when_empty_or_self_copying(string call)
    {
        var source = Source("int[] from={7};int[] to={0};" + call + "return 0;");
        var error = Assert.ThrowsAny<Exception>(() => CSharpDifferentialTests.ExecuteCSharp(source));
        Assert.IsAssignableFrom<ArgumentException>((error as TargetInvocationException)?.InnerException ?? error);
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Contains("范围越界", Assert.Throws<SharpestPanicException>(() => compilation.Interpret()).Message);
    }

    [Fact]
    public void All_arguments_execute_before_range_validation()
    {
        var source = Source("int[] from={7};int[] to={0};Array.Copy(from,-1,to,0,Fail());return 0;", "static int Fail(){int zero=0;return 1/zero;}");
        var error = Assert.ThrowsAny<Exception>(() => CSharpDifferentialTests.ExecuteCSharp(source));
        Assert.IsType<DivideByZeroException>((error as TargetInvocationException)?.InnerException ?? error);
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Contains("除数为零", Assert.Throws<SharpestPanicException>(() => compilation.Interpret()).Message);
    }

    [Fact]
    public void Forged_runtime_paths_do_not_grant_copy_proofs()
    {
        var source = "namespace System{static class Array{public static void Copy<T>(T[] from,T[] to,int length){to[0]=from[0];}}}static class Program{static int Main()=>7;}";
        var compilation = Compilation.Create([new SourceFile("<sharpest-runtime>/Array.sp", source)]);
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == "SHP3014");
    }

    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Native_copy_preserves_overlap_values_and_zero_size_range_checks(bool panic)
    {
        var source = panic
            ? Source("Unit[] from=new Unit[3];Unit[] to=new Unit[1];Array.Copy(from,to,2);return 7;", types: "struct Unit{}")
            : Source("""
                int[] data={1,2,3,7};Array.Copy(data,0,data,1,3);if(data[1]!=1||data[2]!=2||data[3]!=3)return 1;
                Array.Copy(destinationArray:data,sourceArray:data,sourceIndex:1,destinationIndex:0,length:3);if(data[0]!=1||data[1]!=2||data[2]!=3)return 2;
                Row[] rows={new(){Key=7,A=11,B=13,C=17,D=19}};Row[] target=new Row[2];Array.Copy(rows,0,target,1,1);target[1].Key=99;if(rows[0].Key!=7||target[1].D!=19)return 3;
                bool?[] flags={true,null,false};bool?[] copies=new bool?[3];Array.Copy(flags,copies,3);if(!copies[0].Value||copies[1] is not null||copies[2].Value)return 4;
                Func<int>[] readers={static()=>7};Func<int>[] other={static()=>1};Array.Copy(readers,other,1);if(other[0]()!=7)return 5;
                short[] small={1,7};short[] output=new short[2];Transfer(in small,ref output);if(output[1]!=7)return 6;
                (int Key,bool Active)[] tuples={(7,true)};(int Id,bool Enabled)[] renamed=new (int,bool)[1];Array.Copy(tuples,renamed,1);if(renamed[0].Id!=7||!renamed[0].Enabled)return 8;
                int trace=0;Array.Copy(destinationArray:Once(ref output,ref trace,2),sourceArray:Once(ref small,ref trace,1),length:Arg(ref trace));if(trace!=213||output[1]!=7)return 9;
                Unit[] units=new Unit[3];Array.Copy(units,0,units,1,2);Array.Copy(units,3,units,3,0);
                int[] empty=Array.Empty<int>();Array.Copy(empty,empty,0);data[0]=7;return data[0];
                """, "static void Transfer<T>(in T[] from,ref T[] to)where T:unmanaged=>Array.Copy(from,to,from.Length);static ref short[] Once(ref short[] data,ref int trace,int digit){trace=trace*10+digit;return ref data;}static int Arg(ref int trace){trace=trace*10+3;return 2;}",
                "struct Row{public long Key,A,B,C,D;}struct Unit{}");
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        if (!panic) Assert.Equal(7, compilation.InterpretWithResources().ExitCode);
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "array-copy.exe"), optimize: true);
        Assert.Equal(panic ? 70 : 7, (await ProcessRunner.RunAsync(build.ExecutablePath, [], timeout: TimeSpan.FromSeconds(10))).ExitCode);
    }
}

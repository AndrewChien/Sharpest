using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class CsvEntityMappingTests
{
    private static SourceFile Read(string path) => new(Path.GetFileName(path), File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "TestInputs", path)));
    private static SourceFile[] Inputs => new[] {"CsvRow", "CsvOptions", "CsvFieldRange", "CsvFieldConverters", "CsvFieldMapping", "CsvEntityMapping", "CsvBufferReader", "CsvTokenizer", "CsvMappingError"}
        .Select(n => Read(Path.Combine("TinyCsvParser", n + ".sp"))).Concat(new[] {Read("Utf16String.sp"), Read("Utf16Parser.sp")}).ToArray();
    private static Compilation Compile(string source) => Compilation.Create([.. Inputs, new("main.sp", source)]);
    private const string AttributeDefinition = "namespace Sharpest.CompilerServices{[System.AttributeUsage(System.AttributeTargets.Method|System.AttributeTargets.Property)]public sealed class ReadOnlyReceiverAttribute:System.Attribute{}}";
    private const string Prefix = "using System;using System.Collections.Generic;using Sharpest;using Sharpest.Text;using Sharpest.CompilerServices;using TinyCsvParser.Models;using TinyCsvParser.Native;";
    private const string Types = """
        struct Person { public int Id; public bool Active; }
        readonly struct PersonFactory : ICsvEntityFactory<Person> { public Person Create()=>new(){Id=-3}; }
        readonly struct IdSetter : ICsvMemberSetter<Person,int> { public void Set(ref Person entity,int value){entity.Id=value;} }
        readonly struct ActiveSetter : ICsvMemberSetter<Person,bool> { public void Set(ref Person entity,bool value){entity.Active=value;} }
        """;
    private const string Setup = "char[] input={'7','T','r','u','e'};CsvFieldRange[] ranges={new(0,1,false,false),new(1,4,false,false)};CsvRow row=new(input,ranges,CsvOptions.Default,17,23);";
    private const string Seed = "var seed=CsvEntityMapping<Person>.Start(new PersonFactory());";
    private const string Id = "var id=CsvEntityMapping<Person>.Append(seed,new CsvFieldMapping<Int32FieldConverter,int>(0,new()),new IdSetter());";
    private const string Active = "var mapping=CsvEntityMapping<Person>.Append(id,new CsvFieldMapping<BooleanFieldConverter,bool>(1,new()),new ActiveSetter());";
    private const string EmptyRow = "CsvRow row=new(ReadOnlySpan<char>.Empty,ReadOnlySpan<CsvFieldRange>.Empty,CsvOptions.Default,17,23);";
    private const string OwnedTypes = """
        class Leaf { public int Value; }
        struct Box { public Leaf Child; }
        readonly struct Factory : ICsvEntityFactory<Box> { public Box Create()=>new(){Child=new(){Value=1}}; }
        readonly struct Setter : ICsvMemberSetter<Box,Leaf> { public void Set(ref Box entity,Leaf value){entity.Child=value;} }
        readonly struct Discard : ICsvMemberSetter<Box,Leaf> { public void Set(ref Box entity,Leaf value){} }
        readonly struct Converter : ICsvFieldConverter<Leaf> {
            private readonly bool _success;
            public Converter(bool success){_success=success;}
            public bool TryConvert(ReadOnlySpan<char> input,out Leaf value){value=new(){Value=7};return _success;}
        }
        """;
    private static string Source(string body, string types = "", string setup = Setup) => Prefix + Types + types + "static class Program{public static int Main(){" + setup + body + "}}";
    private static string Combined(string source)
    {
        static string Block(string text)
        {
            int start=text.IndexOf("namespace ",StringComparison.Ordinal),semicolon=text.IndexOf(';',start),brace=text.IndexOf('{',start);
            return brace<0||semicolon<brace ? text[start..semicolon]+"{"+text[(semicolon+1)..]+"}" : text[start..];
        }
        return Prefix+string.Concat(Inputs.Select(f=>Block(f.Text)))+source[source.IndexOf("struct Person",StringComparison.Ordinal)..];
    }
    public static IEnumerable<object[]> Values()
    {
        yield return ["two-columns", Source(Seed+Id+Active+"var r=CsvEntityMapping<Person>.Map(in mapping,row,Span<char>.Empty);Person p=r.Unwrap();return p.Id==7&&p.Active?7:0;")];
        yield return ["seed-only", Source(Seed+"var r=CsvEntityMapping<Person>.Map(in seed,row,Span<char>.Empty);return r.Unwrap().Id==-3?7:0;")];
        yield return ["first-failure-short-circuit", Source(Seed+Id+"var mapping=CsvEntityMapping<Person>.Append(id,new CsvFieldMapping<BooleanFieldConverter,bool>(-1,new()),new ActiveSetter());var r=CsvEntityMapping<Person>.Map(in mapping,row,Span<char>.Empty);var e=r.UnwrapErr();return e.RecordIndex==17&&e.LineNumber==23&&e.ColumnIndex==0?7:0;",setup:Setup.Replace("'7'","'x'"))];
        yield return ["second-failure", Source(Seed+Id+Active+"var r=CsvEntityMapping<Person>.Map(in mapping,row,Span<char>.Empty);return r.UnwrapErr().ColumnIndex==1?7:0;",setup:Setup.Replace("'T'","'X'"))];
        yield return ["low-level-failure-publishes-initialized-prefix", Source(Seed+Id+Active+"Person p;int failed;bool ok=mapping.TryMap(row,Span<char>.Empty,out p,out failed);return !ok&&p.Id==7&&!p.Active&&failed==1?7:0;",setup:Setup.Replace("'T'","'X'"))];
        yield return ["success-sentinel", Source(Seed+Id+Active+"Person p;int failed;bool ok=mapping.TryMap(row,Span<char>.Empty,out p,out failed);return ok&&failed==-1&&p.Id==7&&p.Active?7:0;")];
        yield return ["missing-required", Source(Seed+"var mapping=CsvEntityMapping<Person>.Append(seed,new CsvFieldMapping<Int32FieldConverter,int>(99,new()),new IdSetter());var r=CsvEntityMapping<Person>.Map(in mapping,row,Span<char>.Empty);return r.UnwrapErr().ColumnIndex==99?7:0;")];
        yield return ["repeated-setter-order", Source(Seed+Id+"var mapping=CsvEntityMapping<Person>.Append(id,new CsvFieldMapping<Int32FieldConverter,int>(1,new()),new IdSetter());var r=CsvEntityMapping<Person>.Map(in mapping,row,Span<char>.Empty);return r.Unwrap().Id;",setup:Setup.Replace("'T','r','u','e'","'7'").Replace("new(1,4,","new(1,1,"))];
        yield return ["missing-nullable", Source(Seed+"var mapping=CsvEntityMapping<Person>.Append(seed,new CsvFieldMapping<NullableInt32FieldConverter,int?>(99,new()),new NullableSetter());var r=CsvEntityMapping<Person>.Map(in mapping,row,Span<char>.Empty);return r.Unwrap().Id;","readonly struct NullableSetter:ICsvMemberSetter<Person,int?>{public void Set(ref Person p,int? value){p.Id=value is null?7:0;}}")];
        yield return ["owning-class-entity", Source("var seed=CsvEntityMapping<Leaf>.Start(new LeafFactory());var mapping=CsvEntityMapping<Leaf>.Append(seed,new CsvFieldMapping<Int32FieldConverter,int>(0,new()),new LeafSetter());var r=CsvEntityMapping<Leaf>.Map(in mapping,row,Span<char>.Empty);return r.Unwrap().Value;","class Leaf{public int Value;}readonly struct LeafFactory:ICsvEntityFactory<Leaf>{public Leaf Create()=>new();}readonly struct LeafSetter:ICsvMemberSetter<Leaf,int>{public void Set(ref Leaf p,int v){p.Value=v;}}")];
        yield return ["auto-property-entity", Source(Seed+Id+Active+"var r=CsvEntityMapping<Person>.Map(in mapping,row,Span<char>.Empty);Person p=r.Unwrap();return p.Id==7&&p.Active?7:0;")
            .Replace("struct Person { public int Id; public bool Active; }","struct Person { public int Id{get;set;} public bool Active{get;set;} }",StringComparison.Ordinal)];
        yield return ["class-auto-property-entity", Source("var seed=CsvEntityMapping<Leaf>.Start(new LeafFactory());var mapping=CsvEntityMapping<Leaf>.Append(seed,new CsvFieldMapping<Int32FieldConverter,int>(0,new()),new LeafSetter());var r=CsvEntityMapping<Leaf>.Map(in mapping,row,Span<char>.Empty);return r.Unwrap().Value;","class Leaf{public int Value{get;set;}}readonly struct LeafFactory:ICsvEntityFactory<Leaf>{public Leaf Create()=>new();}readonly struct LeafSetter:ICsvMemberSetter<Leaf,int>{public void Set(ref Leaf p,int v){p.Value=v;}}")];
        yield return ["escaped-fields-reuse-scratch",Source(Seed+Id+Active+"char[] scratch=new char[4];var r=CsvEntityMapping<Person>.Map(in mapping,row,scratch);Person p=r.Unwrap();return p.Id==7&&p.Active?7:0;",setup:"char[] input={'\"','7','\"','\"','T','r','u','e','\"'};CsvFieldRange[] ranges={new(0,3,true,true),new(3,6,true,true)};CsvRow row=new(input,ranges,CsvOptions.Default,17,23);")];
        yield return ["result-does-not-borrow-input",Source(Seed+Id+Active+"var r=CsvEntityMapping<Person>.Map(in mapping,row,Span<char>.Empty);input[0]='x';Person p=r.Unwrap();return p.Id;")];
        foreach(var item in Owned()) yield return [item.Name,item.Source];
    }
    private static IEnumerable<(string Name,string Source,string[] Events)> Owned()
    {
        const string seed="var seed=CsvEntityMapping<Box>.Start(new Factory());";
        const string first="var first=CsvEntityMapping<Box>.Append(seed,new CsvFieldMapping<Converter,Leaf>(0,new(true)),new Setter());";
        yield return ("owned-success",Source(seed+first+"var r=CsvEntityMapping<Box>.Map(in first,row,Span<char>.Empty);return r.Unwrap().Child.Value;",OwnedTypes,EmptyRow),["a1:4","a2:4","d1","d2"]);
        yield return ("owned-failure-value",Source(seed+"var mapping=CsvEntityMapping<Box>.Append(seed,new CsvFieldMapping<Converter,Leaf>(0,new(false)),new Setter());var r=CsvEntityMapping<Box>.Map(in mapping,row,Span<char>.Empty);return r.UnwrapErr().ColumnIndex==0?7:0;",OwnedTypes,EmptyRow),["a1:4","a2:4","d2","d1"]);
        yield return ("owned-discarded-value",Source(seed+"var mapping=CsvEntityMapping<Box>.Append(seed,new CsvFieldMapping<Converter,Leaf>(0,new(true)),new Discard());var r=CsvEntityMapping<Box>.Map(in mapping,row,Span<char>.Empty);return r.Unwrap().Child.Value==1?7:0;",OwnedTypes,EmptyRow),["a1:4","a2:4","d2","d1"]);
        yield return ("owned-second-failure",Source(seed+first+"var mapping=CsvEntityMapping<Box>.Append(first,new CsvFieldMapping<Converter,Leaf>(1,new(false)),new Setter());var r=CsvEntityMapping<Box>.Map(in mapping,row,Span<char>.Empty);return r.UnwrapErr().ColumnIndex==1?7:0;",OwnedTypes,EmptyRow),["a1:4","a2:4","d1","a3:4","d3","d2"]);
        yield return ("owned-replacement",Source(seed+first+"var mapping=CsvEntityMapping<Box>.Append(first,new CsvFieldMapping<Converter,Leaf>(1,new(true)),new Setter());var r=CsvEntityMapping<Box>.Map(in mapping,row,Span<char>.Empty);return r.Unwrap().Child.Value;",OwnedTypes,EmptyRow),["a1:4","a2:4","d1","a3:4","d2","d3"]);
        yield return ("owned-factory-configuration",Source("var seed=CsvEntityMapping<Box>.Start(new OwnedFactory(new(){Value=1}));var mapping=CsvEntityMapping<Box>.Append(seed,new CsvFieldMapping<Converter,Leaf>(0,new(true)),new Setter());var r=CsvEntityMapping<Box>.Map(in mapping,row,Span<char>.Empty);return r.Unwrap().Child.Value;",OwnedTypes+"readonly struct OwnedFactory:ICsvEntityFactory<Box>{private readonly Leaf _value;public OwnedFactory(Leaf value){_value=value;}public Box Create()=>new(){Child=new(){Value=_value.Value}};}",EmptyRow),["a1:4","a2:4","a3:4","d2","d3","d1"]);
        yield return ("low-level-owned-out-replacement",Source(seed+"var mapping=CsvEntityMapping<Box>.Append(seed,new CsvFieldMapping<Converter,Leaf>(0,new(false)),new Setter());Box entity=new(){Child=new(){Value=9}};int failed;bool ok=mapping.TryMap(row,Span<char>.Empty,out entity,out failed);return !ok&&failed==0&&entity.Child.Value==1?7:0;",OwnedTypes,EmptyRow),["a1:4","d1","a2:4","a3:4","d3","d2"]);
        string propertyTypes=OwnedTypes.Replace("struct Box { public Leaf Child; }","struct Box { public Leaf Child{get;set;} }",StringComparison.Ordinal);
        yield return ("property-owned-success",Source(seed+first+"var r=CsvEntityMapping<Box>.Map(in first,row,Span<char>.Empty);return r.Unwrap().Child.Value;",propertyTypes,EmptyRow),["a1:4","a2:4","d1","d2"]);
        yield return ("property-owned-failure",Source(seed+"var mapping=CsvEntityMapping<Box>.Append(seed,new CsvFieldMapping<Converter,Leaf>(0,new(false)),new Setter());var r=CsvEntityMapping<Box>.Map(in mapping,row,Span<char>.Empty);return r.UnwrapErr().ColumnIndex==0?7:0;",propertyTypes,EmptyRow),["a1:4","a2:4","d2","d1"]);
        yield return ("property-owned-replacement",Source(seed+first+"var mapping=CsvEntityMapping<Box>.Append(first,new CsvFieldMapping<Converter,Leaf>(1,new(true)),new Setter());var r=CsvEntityMapping<Box>.Map(in mapping,row,Span<char>.Empty);return r.Unwrap().Child.Value;",propertyTypes,EmptyRow),["a1:4","a2:4","d1","a3:4","d2","d3"]);
    }
    [Theory] [MemberData(nameof(Values))]
    public void Entities_match_csharp_hir_and_direct_calls(string name,string source)
    {
        _=name;
        Assert.Equal(7,CSharpDifferentialTests.ExecuteCSharp(Combined(source)+VariantCases.CSharpAdapter+AttributeDefinition));
        var c=Compile(source);Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        var result=c.InterpretWithResources();Assert.Equal(7,result.ExitCode);Assert.Equal(result.AllocationCount,result.DropCount);
        Assert.DoesNotContain(c.Hir!.Types,t=>t.IsInterface);Assert.DoesNotContain(c.Hir.Functions,f=>f.Symbol.Id<0);
        c.EmitLlvm();
    }
    public static IEnumerable<object[]> NativeValues()=>Values().SelectMany(v=>new[]{v.Append(false).ToArray(),v.Append(true).ToArray()});
    [WindowsTheory] [MemberData(nameof(NativeValues))]
    public async Task Native_entities(string name,string source,bool optimize)
    {
        _=name;await Native(Compile(source),optimize,7);
    }
    [Fact]
    public void Full_reader_example_saves_owned_entities_across_reset()
    {
        string source=Read("CsvEntityMappingProgram.sp").Text;
        Assert.Equal(0,CSharpDifferentialTests.ExecuteCSharp(Combined(source)+VariantCases.CSharpAdapter+AttributeDefinition));
        var c=Compile(source);Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        var result=c.InterpretWithResources();Assert.Equal(0,result.ExitCode);Assert.Equal(result.AllocationCount,result.DropCount);
    }
    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Native_full_reader_example(bool optimize)=>await Native(Compile(Read("CsvEntityMappingProgram.sp").Text),optimize,0);

    private static string PropertyReader()=>Read("CsvEntityMappingProgram.sp").Text.Replace(
        "public int Id; public bool Active; public Utf16String Name;",
        "public int Id{get;set;} public bool Active{get;set;} public Utf16String Name{get;set;}",StringComparison.Ordinal);
    [Fact]
    public void Full_reader_with_auto_properties_matches_csharp_and_releases_owned_names()
    {
        string source=PropertyReader();Assert.Contains("public Utf16String Name{get;set;}",source,StringComparison.Ordinal);
        Assert.Equal(0,CSharpDifferentialTests.ExecuteCSharp(Combined(source)+VariantCases.CSharpAdapter+AttributeDefinition));
        var c=Compile(source);Assert.True(c.Success,string.Join("\n",c.Diagnostics));var result=c.InterpretWithResources();
        Assert.Equal(0,result.ExitCode);Assert.Equal(result.AllocationCount,result.DropCount);
    }
    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Native_full_reader_with_auto_properties(bool optimize)=>await Native(Compile(PropertyReader()),optimize,0);

    [Theory]
    [InlineData("readonly struct Bad:ICsvMemberSetter<Box,Leaf>{public void Set(ref Box entity,Leaf value){Leaf old=entity.Child;}}")]
    [InlineData("readonly struct Bad:ICsvEntityFactory<Box>{public Box Create(){Box value;return value;}}")]
    [InlineData("readonly struct Bad:ICsvEntityMapping<Box>{public bool TryMap(CsvRow row,Span<char> scratch,out Box entity,out int column){column=0;return false;}}")]
    public void Implementations_must_restore_and_initialize_owning_outputs(string types)
    {
        var c=Compile(Source("return 0;",OwnedTypes+types));Assert.False(c.Success);Assert.Throws<InvalidOperationException>(()=>c.EmitLlvm());
    }
    [Fact]
    public void Appending_consumes_owning_configuration()
    {
        var c=Compile(Source("var seed=CsvEntityMapping<Box>.Start(new OwnedFactory(new(){Value=1}));var mapping=CsvEntityMapping<Box>.Append(seed,new CsvFieldMapping<Converter,Leaf>(0,new(true)),new Setter());Box entity;int column;seed.TryMap(row,Span<char>.Empty,out entity,out column);return entity.Child.Value;",OwnedTypes+"readonly struct OwnedFactory:ICsvEntityFactory<Box>{private readonly Leaf _value;public OwnedFactory(Leaf value){_value=value;}public Box Create()=>new(){Child=new(){Value=_value.Value}};}"));
        Assert.False(c.Success);Assert.Throws<InvalidOperationException>(()=>c.EmitLlvm());
    }
    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Negative_columns_and_small_scratch_keep_panics(bool optimize)
    {
        await Native(Compile(Source(Seed+"var mapping=CsvEntityMapping<Person>.Append(seed,new CsvFieldMapping<Int32FieldConverter,int>(-1,new()),new IdSetter());CsvEntityMapping<Person>.Map(in mapping,row,Span<char>.Empty);return 0;")),optimize,70);
        await Native(Compile(Source(Seed+Id+"CsvEntityMapping<Person>.Map(in id,row,Span<char>.Empty);return 0;",setup:"char[] input={'\"','7','\"'};CsvFieldRange[] ranges={new(0,3,true,true)};CsvRow row=new(input,ranges,CsvOptions.Default,0,1);")),optimize,70);
    }
    private static async Task Native(Compilation c,bool optimize,int expected)
    {
        Assert.True(c.Success,string.Join("\n",c.Diagnostics));using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(c,Path.Combine(directory.Path,"entity.exe"),optimize);
        Assert.Equal(expected,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }
    internal static IEnumerable<(string Source,string[] Events)> ResourceTraces()=>Owned().Select(v=>(Combined(v.Source),v.Events));
    [Fact]
    public void Resource_fixtures_compile_with_expected_hir_allocation_counts()
    {
        foreach(var fixture in ResourceTraces())
        {
            var c=FrontendTests.Compile(fixture.Source);Assert.True(c.Success,string.Join("\n",c.Diagnostics));
            var result=c.InterpretWithResources();Assert.Equal(7,result.ExitCode);
            Assert.Equal(fixture.Events.Count(e=>e.StartsWith('a')),result.AllocationCount);Assert.Equal(result.AllocationCount,result.DropCount);
            c.EmitLibraryLlvm([new("run","Program.Main")]);
        }
    }
}

using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class BinaryPrimitivesTests
{
    private static readonly (string Name,string Type,string Rust,int Size,ulong Bits,string Value)[] Types =
    [
        ("Int16","short","i16",2,0x89ab,"unchecked((short)0x89ab)"),
        ("UInt16","ushort","u16",2,0xfedc,"(ushort)0xfedc"),
        ("Int32","int","i32",4,0x89abcdef,"unchecked((int)0x89abcdefu)"),
        ("UInt32","uint","u32",4,0xfedcba98,"0xfedcba98u"),
        ("Int64","long","i64",8,0x89abcdef01234567,"unchecked((long)0x89abcdef01234567UL)"),
        ("UInt64","ulong","u64",8,0xfedcba9876543210,"0xfedcba9876543210UL"),
        ("IntPtr","nint","isize",8,0x89abcdef01234567,"unchecked((nint)(long)0x89abcdef01234567UL)"),
        ("UIntPtr","nuint","usize",8,0xfedcba9876543210,"(nuint)0xfedcba9876543210UL"),
        ("Single","float","f32",4,0xffc12345,"BitConverter.UInt32BitsToSingle(0xffc12345u)"),
        ("Double","double","f64",8,0xfff8123456789abc,"BitConverter.UInt64BitsToDouble(0xfff8123456789abcUL)")
    ];
    private const string Imports="using System;using System.Buffers.Binary;";
    private static string Bits(string type,string value) => type switch
    {
        "short"=>"unchecked((ushort)"+value+")", "int"=>"unchecked((uint)"+value+")",
        "long"=>"unchecked((ulong)"+value+")", "nint"=>"unchecked((nuint)"+value+")",
        "float"=>"BitConverter.SingleToUInt32Bits("+value+")", "double"=>"BitConverter.DoubleToUInt64Bits("+value+")",
        _=>value
    };
    private static string Source(string body,string members="",string imports=Imports) =>
        imports+"static class Program{"+members+"public static int Run(){"+body+"}static int Main()=>Run();}";

    private static string AllValues()
    {
        var checks=new List<string>();
        foreach(var (name,type,_,size,bits,value) in Types)
        foreach(var endian in new[]{"LittleEndian","BigEndian"})
        {
            var code=checks.Count+20;
            var expected=$"0x{bits:x}UL";
            var wire=string.Join(" || ",Enumerable.Range(0,size).Select(index=>
                $"bytes[{index+1}]!={(bits>>((endian=="LittleEndian"?index:size-1-index)*8))&255}"));
            checks.Add($$"""
                {
                    Span<byte> bytes=stackalloc byte[{{size+2}}];bytes.Fill(0xa5);
                    BinaryPrimitives.Write{{name}}{{endian}}(bytes.Slice(1),{{value}});
                    if(bytes[0]!=0xa5 || bytes[{{size+1}}]!=0xa5 || {{wire}})return {{code}};
                    {{type}} read=BinaryPrimitives.Read{{name}}{{endian}}(bytes.Slice(1));
                    if({{Bits(type,"read")}}!={{expected}})return {{code}};
                    bool success=BinaryPrimitives.TryRead{{name}}{{endian}}(bytes.Slice(1),out var output);
                    if(!success || {{Bits(type,"output")}}!={{expected}})return {{code}};
                    bool failed=BinaryPrimitives.TryRead{{name}}{{endian}}(bytes.Slice(1,{{size-1}}),out output);
                    if(failed || {{Bits(type,"output")}}!=0)return {{code}};
                    bytes.Fill(0x5a);
                    bool written=BinaryPrimitives.TryWrite{{name}}{{endian}}(bytes.Slice(1,{{size-1}}),{{value}});
                    if(written)return {{code}};
                    for(int i=0;i<bytes.Length;i++)if(bytes[i]!=0x5a)return {{code}};
                    written=BinaryPrimitives.TryWrite{{name}}{{endian}}(bytes.Slice(1),{{value}});
                    if(!written || bytes[0]!=0x5a || bytes[{{size+1}}]!=0x5a || {{wire}})return {{code}};
                }
                """);
        }
        foreach(var (_,type,_,size,bits,value) in Types.Where(type=>type.Type is not ("float" or "double")))
        {
            ulong reversed=0;
            for(var index=0;index<size;index++)reversed=(reversed<<8)|((bits>>(index*8))&255);
            checks.Add($"{{{type} value=BinaryPrimitives.ReverseEndianness({value});if({Bits(type,"value")}!=0x{reversed:x}UL)return 80;}}");
        }
        checks.Add("if(BinaryPrimitives.ReverseEndianness((byte)0xab)!=0xab || BinaryPrimitives.ReverseEndianness((sbyte)(-123))!=-123)return 81;");
        // Keep each input in a small CFG rather than making borrow analysis process one giant test function.
        var members=string.Concat(checks.Select((check,index)=>$"static int Check{index}(){{{check}return 0;}}"));
        var calls="int result=0;"+string.Concat(checks.Select((_,index)=>$"result=Check{index}();if(result!=0)return result;"));
        return Source(calls+"return Sharpest.Binary.Api.Run();",members);
    }

    [Fact]
    public async Task All_scalar_apis_preserve_wire_bytes_bits_and_short_buffer_results_without_heap_allocations()
    {
        var model=await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory,"TestInputs","BinaryPrimitives","Api.sp"));
        var compilation=Compilation.Create(new SourceFile("model.sp",model),new SourceFile("values.sp",AllValues()));
        Assert.True(compilation.Success,string.Join(Environment.NewLine,compilation.Diagnostics));
        var result=compilation.InterpretWithResources();
        Assert.Equal(0,result.ExitCode);
        Assert.Equal(0,result.AllocationCount);
        Assert.Equal(0,result.DropCount);
        Assert.Equal(0,result.ReallocationCount);
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    public static IEnumerable<object[]> Bindings()
    {
        yield return [Source("ReadOnlySpan<byte> data=[1,2,3,4];return B.ReadUInt32BigEndian(data)==0x01020304u?7:0;",imports:"using System;using B=System.Buffers.Binary.BinaryPrimitives;")];
        yield return [Source("ReadOnlySpan<byte> data=[1,2];return B.BinaryPrimitives.ReadUInt16LittleEndian(data)==513?7:0;",imports:"using System;using B=System.Buffers.Binary;")];
        yield return [Source("ReadOnlySpan<byte> data=[1,2];return ReadUInt16BigEndian(data)==258?7:0;",imports:"using System;using static System.Buffers.Binary.BinaryPrimitives;")];
        yield return [Source("ReadOnlySpan<byte> data=[1,2];return global::System.Buffers.Binary.BinaryPrimitives.ReadUInt16BigEndian(data)==258?7:0;",imports:"using System;")];
        yield return [Source("Span<byte> data=stackalloc byte[4];Reader reader=BinaryPrimitives.ReadUInt32BigEndian;Writer writer=BinaryPrimitives.WriteUInt32BigEndian;writer(data,7);return reader(data)==7?7:0;","delegate uint Reader(ReadOnlySpan<byte> source);delegate void Writer(Span<byte> destination,uint value);")];
        yield return [Source("Span<byte> data=stackalloc byte[4];int calls=0;BinaryPrimitives.WriteUInt32BigEndian(value:Value(ref calls),destination:Target(data,ref calls));return calls==12&&BinaryPrimitives.ReadUInt32BigEndian(data)==7?7:0;","static uint Value(ref int calls){calls=calls*10+1;return 7;}static Span<byte> Target(Span<byte> data,ref int calls){calls=calls*10+2;return data;}")];
        yield return [Source("return nameof(BinaryPrimitives.TryReadInt32LittleEndian)==\"TryReadInt32LittleEndian\"?7:0;")];
        yield return ["namespace System.Buffers.Binary{static class BinaryPrimitives{public static int ReadUInt32BigEndian(int value)=>7;}}static class Program{static int Main()=>System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(0);}"];
        yield return ["namespace System.Buffers.Binary.BinaryPrimitives{static class Value{public static int Read()=>7;}}static class Program{static int Main()=>System.Buffers.Binary.BinaryPrimitives.Value.Read();}"];
        yield return [Source("Span<byte> data=stackalloc byte[]{0x3f,0x80,0,0};float value=BinaryPrimitives.ReadSingleBigEndian(data);BinaryPrimitives.WriteSingleBigEndian(data,value);return value==1f&&data[0]==0x3f?7:0;",imports:Imports+"namespace System{static class BitConverter{public static uint SingleToUInt32Bits(float value)=>0;public static float UInt32BitsToSingle(uint value)=>0;}}")];
    }

    [Theory]
    [MemberData(nameof(Bindings))]
    public void Names_delegates_shadowing_and_argument_order_use_existing_binding(string source)
    {
        var compilation=Compilation.Create(new SourceFile("binding.sp",source));
        Assert.True(compilation.Success,string.Join(Environment.NewLine,compilation.Diagnostics));
        Assert.Equal(7,compilation.Interpret());
    }

    [Theory]
    [InlineData("ReadOnlySpan<byte> data=[1,2,3,4];BinaryPrimitives.WriteUInt32BigEndian(data,7);")]
    [InlineData("ReadOnlySpan<int> data=[1,2];_=BinaryPrimitives.ReadInt32BigEndian(data);")]
    [InlineData("ReadOnlySpan<byte> data=[1,2,3,4];uint value=0;_=BinaryPrimitives.TryReadUInt32LittleEndian(data,value);")]
    [InlineData("ReadOnlySpan<byte> data=[1,2,3,4];int value;_=BinaryPrimitives.TryReadUInt32LittleEndian(data,out value);")]
    [InlineData("ReadOnlySpan<byte> data=[1,2,3,4];_=BinaryPrimitives.ReadUInt32LittleEndian(data:data);")]
    [InlineData("ReadOnlySpan<byte> data=[1,2,3,4];_=BinaryPrimitives.ReadUInt32LittleEndian<int>(data);")]
    [InlineData("ReadOnlySpan<byte> data=[1,2,3,4];_=BinaryPrimitives.ReadByteLittleEndian(data);")]
    [InlineData("Span<uint> data=stackalloc uint[1];BinaryPrimitives.ReverseEndianness(data,data);")]
    public void Unsupported_shapes_and_readonly_or_output_mismatches_remain_errors(string body) =>
        Assert.False(Compilation.Create(new SourceFile("invalid.sp",Source(body+"return 0;"))).Success);

    [Fact]
    public void Borrowed_sources_keep_permissions_and_unused_namespace_imports_do_not_load_the_facade()
    {
        var blocked=Compilation.Create(new SourceFile("borrow.sp",Source("Span<byte> data=stackalloc byte[4];ReadOnlySpan<byte> saved=data;BinaryPrimitives.WriteUInt32LittleEndian(data,7);return saved[0];")));
        Assert.Contains(blocked.Diagnostics,diagnostic=>diagnostic.Code=="OWN2002");
        var unused=Compilation.Create(new SourceFile("unused.sp","using System.Buffers;using System.Buffers.Binary;static class Program{static int Main()=>7;}"));
        Assert.True(unused.Success,string.Join(Environment.NewLine,unused.Diagnostics));
        Assert.DoesNotContain(unused.Hir!.Functions,function=>function.Symbol.Container=="System.Buffers.Binary.BinaryPrimitives");
        var global=Compilation.Create(new SourceFile("global.sp","global using System.Buffers.Binary;"),new SourceFile("main.sp",Source("ReadOnlySpan<byte> data=[1,2];return BinaryPrimitives.ReadUInt16BigEndian(data)==258?7:0;",imports:"using System;")));
        Assert.True(global.Success,string.Join(Environment.NewLine,global.Diagnostics));
        Assert.Equal(7,global.Interpret());
    }

    [Fact]
    public void Only_trusted_resource_syntax_gets_raw_bitcast_bodies()
    {
        var compilation=Compilation.Create(new SourceFile("<sharpest-runtime>/BinaryPrimitives.sp","static class Program{private static uint SingleBits(float value)=>7;static int Main()=>(int)SingleBits(1f);}"));
        Assert.True(compilation.Success,string.Join(Environment.NewLine,compilation.Diagnostics));
        Assert.Equal(7,compilation.Interpret());
    }

    [Fact]
    public void Scalar_signatures_and_parameter_names_match_the_installed_dotnet_reference()
    {
        var compilation=Compilation.Create(new SourceFile("api.sp",Source("return BinaryPrimitives.ReverseEndianness((byte)7);")));
        Assert.True(compilation.Success,string.Join(Environment.NewLine,compilation.Diagnostics));
        var methods=compilation.Hir!.Functions.Select(function=>function.Symbol).Where(function=>
            function.Container=="System.Buffers.Binary.BinaryPrimitives"&&function.IsAccessibleOutsideContainer).ToArray();
        Assert.Equal(90,methods.Length);
        var reference=typeof(System.Buffers.Binary.BinaryPrimitives).GetMethods();
        static string TypeName(Type type) => type.IsByRef ? TypeName(type.GetElementType()!) : type.Name switch
        {
            "Byte"=>"byte","SByte"=>"sbyte","Int16"=>"short","UInt16"=>"ushort","Int32"=>"int","UInt32"=>"uint","Int64"=>"long","UInt64"=>"ulong",
            "IntPtr"=>"nint","UIntPtr"=>"nuint","Single"=>"float","Double"=>"double","Boolean"=>"bool","Void"=>"void",
            "ReadOnlySpan\u00601" when type.GenericTypeArguments[0]==typeof(byte)=>"ReadOnlySpan<byte>",
            "Span\u00601" when type.GenericTypeArguments[0]==typeof(byte)=>"Span<byte>",_=>type.Name
        };
        foreach(var method in methods)
        {
            var match=Assert.Single(reference,member=>member.Name==method.SourceName&&TypeName(member.ReturnType)==method.ReturnType.Name&&
                member.GetParameters().Select(parameter=>(TypeName(parameter.ParameterType),parameter.IsOut)).SequenceEqual(method.Parameters.Select(parameter=>(parameter.Type.Name,parameter.Mode==ParameterMode.Out))));
            Assert.Equal(match.GetParameters().Select(parameter=>parameter.Name),method.Parameters.Select(parameter=>parameter.Name));
        }
    }

    [Theory]
    [InlineData("ReadOnlySpan<byte> data=[1,2,3];_=BinaryPrimitives.ReadUInt32LittleEndian(data);")]
    [InlineData("Span<byte> data=stackalloc byte[3];BinaryPrimitives.WriteUInt32BigEndian(data,7);")]
    public void Ordinary_short_buffers_use_the_existing_bounds_failure(string body)
    {
        var compilation=Compilation.Create(new SourceFile("short.sp",Source(body+"return 0;")));
        Assert.True(compilation.Success,string.Join(Environment.NewLine,compilation.Diagnostics));
        Assert.Throws<SharpestPanicException>(()=>compilation.Interpret());
    }

    [WindowsTheory]
    [InlineData(true)]
    public async Task Rust_consumer_checks_dynamic_wire_formats_all_widths_and_try_failures(bool optimize)
    {
        using var directory=new TestDirectory();
        var inputs=Path.Combine(AppContext.BaseDirectory,"TestInputs","BinaryPrimitives");
        var model=await File.ReadAllTextAsync(Path.Combine(inputs,"Api.sp"));
        var consumer=await File.ReadAllTextAsync(Path.Combine(inputs,"consumer.rs"));
        var exports=new List<NativeExport>{new("read32le","Sharpest.Binary.Api.Read32Little"),new("read32be","Sharpest.Binary.Api.Read32Big"),
            new("try_decode","Sharpest.Binary.Api.TryDecode"),new("try_encode","Sharpest.Binary.Api.TryEncode"),new("reverse","Sharpest.Binary.Api.Reverse"),new("run","Program.Run")};
        var methods="";var imports="";var checks="";
        for(var index=0;index<Types.Length;index++)
        foreach(var endian in new[]{"LittleEndian","BigEndian"})
        {
            var (name,type,rust,size,_,_)=Types[index];var id=index+"_"+(endian=="LittleEndian"?"le":"be");var order=endian=="LittleEndian"?"le":"be";
            methods+=$"public static {type} Codec{id}(ReadOnlySpan<byte> source,Span<byte> destination,out {type} previous){{{type} value=BinaryPrimitives.Read{name}{endian}(source);BinaryPrimitives.Write{name}{endian}(destination,value);bool read=BinaryPrimitives.TryRead{name}{endian}(source,out previous);bool written=BinaryPrimitives.TryWrite{name}{endian}(destination,value);return value;}}";
            methods+=$"public static int Try{id}(ReadOnlySpan<byte> source,Span<byte> destination,out {type} value){{if(!BinaryPrimitives.TryRead{name}{endian}(source,out value))return 1;return BinaryPrimitives.TryWrite{name}{endian}(destination,value)?0:2;}}";
            exports.Add(new("codec_"+id,"Codec.Codec"+id));exports.Add(new("try_"+id,"Codec.Try"+id));
            imports+=$"fn codec_{id}(source:*const u8,length:i32,destination:*mut u8,capacity:i32,value:*mut {rust})->{rust};fn try_{id}(source:*const u8,length:i32,destination:*mut u8,capacity:i32,value:*mut {rust})->i32;";
            var unsigned=size==2?"u16":size==4?"u32":"u64";
            var fromBits=type=="float"?"f32::from_bits(bits as u32)":type=="double"?"f64::from_bits(bits)":"bits as "+rust;
            var toBits=type is "float" or "double" ? ".to_bits()" : " as "+unsigned;
            var patterns=type=="float"?"[0u64,1,0x80000000,0x7f800000,0xff800000,0x7fc12345,0x7f812345,0xff812345]":type=="double"?"[0u64,1,0x8000000000000000,0x7ff0000000000000,0xfff0000000000000,0x7ff8123456789abc,0x7ff0123456789abc,0xfff0123456789abc]":"[0u64,1,u64::MAX,0x8000000000000000,0x89abcdef01234567]";
            checks+=$$"""
                for bits in {{patterns}} {
                    let value={{fromBits}};let wire=value.to_{{order}}_bytes();
                    let mut source=[0xa5u8;10];source[1..{{size+1}}].copy_from_slice(&wire);
                    let mut destination=[0x5au8;10];let mut previous=0 as {{rust}};
                    let result=codec_{{id}}(source.as_ptr().add(1),{{size+1}},destination.as_mut_ptr().add(1),{{size+1}},&mut previous);
                    assert_eq!(result{{toBits}},value{{toBits}});assert_eq!(previous{{toBits}},value{{toBits}});
                    assert_eq!(&destination[1..{{size+1}}],&wire);assert_eq!((destination[0],destination[{{size+1}}]),(0x5a,0x5a));
                    destination.fill(0x5a);
                    assert_eq!(try_{{id}}(source.as_ptr().add(1),{{size}},destination.as_mut_ptr().add(1),{{size}},&mut previous),0);
                    assert_eq!(&destination[1..{{size+1}}],&wire);
                    destination.fill(0x5a);
                    assert_eq!(try_{{id}}(source.as_ptr().add(1),{{size-1}},destination.as_mut_ptr().add(1),{{size}},&mut previous),1);
                    assert_eq!(previous{{toBits}},0);assert_eq!(destination,[0x5a;10]);
                    assert_eq!(try_{{id}}(source.as_ptr().add(1),{{size}},destination.as_mut_ptr().add(1),{{size-1}},&mut previous),2);
                    assert_eq!(previous{{toBits}},value{{toBits}});assert_eq!(destination,[0x5a;10]);
                    assert_eq!(try_{{id}}(std::ptr::null(),0,std::ptr::null_mut(),0,&mut previous),1);assert_eq!(previous{{toBits}},0);
                }
                """;
        }
        foreach(var (name,type,rust,_,_,_) in Types.Where(type=>type.Type is not ("float" or "double")).Concat(new[]{("Byte","byte","u8",1,0UL,""),("SByte","sbyte","i8",1,0UL,"")}))
        {
            methods+=$"public static {type} Reverse{name}({type} value)=>BinaryPrimitives.ReverseEndianness(value);";
            exports.Add(new("reverse_"+name,"Codec.Reverse"+name));
            imports+=$"fn reverse_{name}(value:{rust})->{rust};";
            checks+=$"for bits in [0u64,1,u64::MAX,0x89abcdef01234567]{{let value=bits as {rust};assert_eq!(reverse_{name}(value),value.swap_bytes());}}";
        }
        var source=Imports+"static class Codec{"+methods+"}"+AllValues()[Imports.Length..];
        var compilation=Compilation.Create(new SourceFile("model.sp",model),new SourceFile("native.sp",source));
        Assert.True(compilation.Success,string.Join(Environment.NewLine,compilation.Diagnostics));
        await NativeBuild.BuildLibraryAsync(compilation,Path.Combine(directory.Path,"binary.dll"),exports,optimize).WaitAsync(TimeSpan.FromSeconds(30));
        consumer=consumer.Replace("assert_eq!(run(),0);","assert_eq!(run(),0);check_all();",StringComparison.Ordinal).Replace("fn main() {","fn main() {if let Some(mode)=std::env::args().nth(1){unsafe{if mode==\"short-read\"{let source=[0u8;3];read32le(source.as_ptr(),3);}else{let source=[0u8;4];let mut target=[0u8;3];let mut value=0u32;codec_3_le(source.as_ptr(),4,target.as_mut_ptr(),3,&mut value);}std::process::exit(99);}}",StringComparison.Ordinal);
        consumer+="#[link(name=\"binary\")]extern \"C\"{"+imports+"}unsafe fn check_all(){"+checks+"}";
        var rustFile=Path.Combine(directory.Path,"consumer.rs");await File.WriteAllTextAsync(rustFile,consumer);
        var executable=Path.Combine(directory.Path,"consumer.exe");
        var build=await ProcessRunner.RunAsync("rustc",["--edition=2021","-C","opt-level=2","-C","panic=abort","-L","native="+directory.Path,rustFile,"-o",executable],TimeSpan.FromSeconds(25));
        Assert.True(build.ExitCode==0,build.StandardOutput+build.StandardError);
        var result=await ProcessRunner.RunAsync(executable,[],TimeSpan.FromSeconds(5));
        Assert.True(result.ExitCode==0,result.StandardOutput+result.StandardError);Assert.Equal("ok",result.StandardOutput.Trim());
        foreach(var mode in new[]{"short-read","short-write"})
        {
            var rejected=await ProcessRunner.RunAsync(executable,[mode],TimeSpan.FromSeconds(5));Assert.Equal(70,rejected.ExitCode);
        }
    }
}

using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class NativeEnumAbiTests
{
    private static readonly (string Name,string Rust,string Value,string RustValue,string Llvm,int Size)[] Types =
    [
        ("byte","u8","255","255u8","i8",1), ("sbyte","i8","-123","-123i8","i8",1),
        ("short","i16","-12345","-12345i16","i16",2), ("ushort","u16","65432","65432u16","i16",2),
        ("int","i32","-1234567","-1234567i32","i32",4), ("uint","u32","4000000000u","4000000000u32","i32",4),
        ("long","i64","-5000000000L","-5000000000i64","i64",8), ("ulong","u64","18000000000000000000UL","18000000000000000000u64","i64",8)
    ];
    public static IEnumerable<object[]> EnumTypes() => Types.Select(type=>new object[]{type.Name,type.Value,type.Llvm,type.Size});
    private static Compilation Compile(string source) => Compilation.Create(new SourceFile("enum-native.sp",source));

    [Theory] [MemberData(nameof(EnumTypes))]
    public void Enum_imports_keep_integer_width_and_enum_identity(string type,string value,string llvm,int size)
    {
        _ = size;
        var compilation=Compile("using System;using System.Runtime.InteropServices;enum E:"+type+"{Zero,One}unsafe static class Program{"+
            "[DllImport(\"fixture.dll\")]static extern E Echo(E value);[DllImport(\"fixture.dll\")]static extern E Read(in E value);"+
            "[DllImport(\"fixture.dll\")]static extern void Change(ref E value);[DllImport(\"fixture.dll\")]static extern void Write(out E value);"+
            "[DllImport(\"fixture.dll\")]static extern int Copy(ReadOnlySpan<E> source,Span<E> destination);"+
            "static int Main(){E value=(E)("+value+");value=Echo(value);_ = Read(in value);Change(ref value);Write(out value);"+
            "E[] source={value};E[] destination={default};return Copy(source,destination);}}");
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var ir=compilation.EmitLlvm();
        Assert.Matches("call "+llvm+@" %\w+\("+llvm+" ",ir);
        Assert.Matches("call "+llvm+@" %\w+\(ptr ",ir);
        Assert.Matches(@"call i32 %\w+\(ptr %\w+, i32 %\w+, ptr %\w+, i32 %\w+\)",ir);
        var echo=compilation.Lir!.Functions.SelectMany(function=>function.Blocks).SelectMany(block=>block.Instructions)
            .OfType<LirCall>().Single(call=>call.Function.SourceName=="Echo").Function;
        Assert.IsType<EnumTypeSymbol>(echo.ReturnType);
        Assert.Same(echo.ReturnType,echo.Parameters[0].Type);
    }

    [Theory] [MemberData(nameof(EnumTypes))]
    public void Enum_exports_keep_typed_copyout_and_buffer_shape(string type,string value,string llvm,int size)
    {
        _ = value;
        var compilation=Compilation.CreateLibrary(new SourceFile("enum-export.sp","using System;enum E:"+type+"{Zero,One}static class Api{"+
            "public static E Echo(E value)=>value;public static void Write(E value,out E output){output=value;}"+
            "public static int Copy(ReadOnlySpan<E> source,Span<E> destination,out E last){destination[0]=source[0];last=source[0];return source.Length;}}"));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var ir=compilation.EmitLibraryLlvm([new("echo","Api.Echo"),new("write","Api.Write"),new("copy","Api.Copy")]);
        Assert.Contains("define "+llvm+" @sharpest_export_echo("+llvm+" %a0)",ir);
        Assert.Contains("define void @sharpest_export_write("+llvm+" %a0, ptr %a1)",ir);
        Assert.Contains("store "+llvm+" %a1_value, ptr %a1, align "+size,ir);
        Assert.Contains("define i32 @sharpest_export_copy(ptr %a0_data, i32 %a0_length, ptr %a1_data, i32 %a1_length, ptr %a2)",ir);
        Assert.Contains("%a0_range_start",ir);
    }

    [Fact]
    public void Entry_contracts_keep_distinct_enum_and_integer_types()
    {
        foreach(var type in new[]{"Other","int","ReadOnlySpan<E>"}){
            var compilation=Compile("using System;using System.Runtime.InteropServices;enum E{Zero}enum Other{Zero}static class Program{"+
                "[DllImport(\"fixture.dll\",EntryPoint=\"echo\")]static extern E First(E value);"+
                "[DllImport(\"fixture.dll\",EntryPoint=\"echo\")]static extern E Second("+type+" value);static int Main()=>0;}");
            Assert.Contains(compilation.Diagnostics,diagnostic=>diagnostic.Code=="SHP3072");
        }
    }

    [Theory]
    [InlineData("Other value=default;_ = Echo(value);")]
    [InlineData("int value=1;_ = Echo(value);")]
    [InlineData("int value=1;Change(ref value);")]
    [InlineData("Other[] values={default};_ = Count(values);")]
    public void Calls_keep_nominal_value_reference_and_element_types(string body)
    {
        var compilation=Compile("using System;using System.Runtime.InteropServices;enum E{Zero}enum Other{Zero}unsafe static class Program{"+
            "[DllImport(\"fixture.dll\")]static extern E Echo(E value);[DllImport(\"fixture.dll\")]static extern void Change(ref E value);"+
            "[DllImport(\"fixture.dll\")]static extern int Count(ReadOnlySpan<E> values);static int Main(){"+body+"return 0;}}");
        Assert.Contains(compilation.Diagnostics,diagnostic=>diagnostic.Code=="SHP1004");
    }

    [Fact]
    public void Enum_alias_and_optional_value_keep_the_declared_contract()
    {
        var compilation=Compile("using System.Runtime.InteropServices;using Code=Domain.Code;namespace Domain{enum Code:ushort{Zero,One}}"+
            "unsafe static class Program{[DllImport(\"fixture.dll\")]static extern Code Read(Code value=Code.One);static int Main()=>(int)Read();}");
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Matches(@"call i16 %\w+\(i16 1\)",compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("E?","")] [InlineData("in E","")] [InlineData("ref E","")]
    [InlineData("out E?","value=null;")] [InlineData("ReadOnlySpan<E?>","")] [InlineData("E[]","")]
    public void Other_enum_shapes_do_not_become_exportable(string parameter,string body)
    {
        var compilation=Compilation.CreateLibrary(new SourceFile("enum-invalid.sp","using System;enum E{Zero}static class Api{public static void Run("+parameter+" value){"+body+"}}"));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Throws<ArgumentException>(()=>compilation.EmitLibraryLlvm([new("run","Api.Run")]));
    }

    [Theory]
    [InlineData("E? Read(E value)")] [InlineData("E Read(ref E? value)")] [InlineData("E Read(ReadOnlySpan<E?> values)")]
    public void Nullable_enum_shapes_remain_outside_the_import_abi(string declaration)
    {
        var compilation=Compile("using System;using System.Runtime.InteropServices;enum E{Zero}static class Program{"+
            "[DllImport(\"fixture.dll\")]static extern "+declaration+";static int Main()=>0;}");
        Assert.Contains(compilation.Diagnostics,diagnostic=>diagnostic.Code=="SHP3072");
    }

    [WindowsTheory] [InlineData(true)]
    public async Task Rust_integer_abi_roundtrips_all_enum_widths_through_imports_and_exports(bool optimize)
    {
        using var directory=new TestDirectory();
        var fixture=Path.Combine(directory.Path,"enum_fixture.dll");
        var rust=Path.Combine(directory.Path,"fixture.rs");
        var rustFunctions=Types.Select((type,index)=>$"#[no_mangle] pub extern \"C\" fn echo_{index}(value:{type.Rust})->{type.Rust}{{value}}\n"+
            $"#[no_mangle] pub unsafe extern \"C\" fn read_{index}(value:*const {type.Rust})->{type.Rust}{{*value}}\n"+
            $"#[no_mangle] pub unsafe extern \"C\" fn change_{index}(output:*mut {type.Rust},value:{type.Rust}){{output.write(value);}}\n"+
            $"#[no_mangle] pub unsafe extern \"C\" fn write_{index}(value:{type.Rust},output:*mut {type.Rust}){{output.write(value);}}\n"+
            $"#[no_mangle] pub unsafe extern \"C\" fn copy_{index}(source:*const {type.Rust},length:i32,destination:*mut {type.Rust},capacity:i32,last:*mut {type.Rust})->i32{{"+
            "last.write(0);if length<0 || capacity<length{return -1;}for i in 0..length as usize{let value=source.add(i).read();destination.add(i).write(value);last.write(value);}length}");
        await File.WriteAllTextAsync(rust,string.Join("\n",rustFunctions));
        var rustBuild=await ProcessRunner.RunAsync("rustc",["--edition=2021","--crate-type=cdylib","-C","opt-level=1","-C","panic=abort",rust,"-o",fixture],TimeSpan.FromSeconds(25));
        Assert.True(rustBuild.ExitCode==0,rustBuild.StandardOutput+rustBuild.StandardError);
        var enums=string.Join("",Types.Select((type,index)=>$"enum Code{index}:{type.Name}{{Zero,One,Alias=One}}"));
        var imports=string.Join("",Types.Select((type,index)=>$"[DllImport(\"enum_fixture.dll\",EntryPoint=\"echo_{index}\")]public static extern Code{index} Echo{index}(Code{index} value);"+
            $"[DllImport(\"enum_fixture.dll\",EntryPoint=\"read_{index}\")]public static extern Code{index} Read{index}(in Code{index} value);"+
            $"[DllImport(\"enum_fixture.dll\",EntryPoint=\"change_{index}\")]public static extern void Change{index}(ref Code{index} output,Code{index} value);"+
            $"[DllImport(\"enum_fixture.dll\",EntryPoint=\"write_{index}\")]public static extern void Write{index}(Code{index} value,out Code{index} output);"+
            $"[DllImport(\"enum_fixture.dll\",EntryPoint=\"copy_{index}\")]public static extern int Copy{index}(ReadOnlySpan<Code{index}> source,Span<Code{index}> destination,out Code{index} last);"));
        var checks=string.Join("",Types.Select((type,index)=>$"{{Code{index} value=(Code{index})({type.Value});if(Native.Echo{index}(value)!=value || Native.Read{index}(in value)!=value)return {index+1};"+
            $"Native.Change{index}(ref value,Code{index}.One);if(value!=Code{index}.One)return {index+1};Native.Write{index}((Code{index})({type.Value}),out value);if(value!=(Code{index})({type.Value}))return {index+1};"+
            $"Code{index}[] source={{Code{index}.One,value}};Code{index}[] destination={{default,default}};if(Native.Copy{index}(source,destination,out var last)!=2 || destination[0]!=Code{index}.One || destination[1]!=value || last!=value)return {index+1};}}"));
        var wrappers=string.Join("",Types.Select((type,index)=>$"public static Code{index} Echo{index}(Code{index} value)=>Native.Echo{index}(value);"+
            $"public static void Write{index}(Code{index} value,out Code{index} output)=>Native.Write{index}(value,out output);"+
            $"public static int Copy{index}(ReadOnlySpan<Code{index}> source,Span<Code{index}> destination,out Code{index} last)=>Native.Copy{index}(source,destination,out last);"));
        var source="using System;using System.Runtime.InteropServices;"+enums+"static class Native{"+imports+"}unsafe static class Api{"+wrappers+
            "public static int Run(){"+checks+"return 0;}static int Main(){int result=Run();Console.WriteLine(result);return result;}}";
        var compilation=Compilation.Create(new SourceFile(Path.Combine(directory.Path,"Program.sp"),source));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var interpreted=compilation.InterpretWithResources();
        Assert.Equal(0,interpreted.ExitCode);
        Assert.Equal("0\n",interpreted.StandardOutput.Replace("\r\n","\n"));
        Assert.Equal(interpreted.AllocationCount,interpreted.DropCount);
        var exports=new List<NativeExport>{new("run","Api.Run")};
        foreach(var index in Enumerable.Range(0,Types.Length))foreach(var name in new[]{"Echo","Write","Copy"})exports.Add(new(name.ToLowerInvariant()+index,"Api."+name+index));
        await NativeBuild.BuildLibraryAsync(compilation,Path.Combine(directory.Path,"consumer.dll"),exports,optimize).WaitAsync(TimeSpan.FromSeconds(30));
        var foreign=Path.Combine(directory.Path,"consumer.rs");
        var declarations=string.Join("\n",Types.Select((type,index)=>$"fn echo{index}(value:{type.Rust})->{type.Rust};fn write{index}(value:{type.Rust},output:*mut {type.Rust});"+
            $"fn copy{index}(source:*const {type.Rust},length:i32,destination:*mut {type.Rust},capacity:i32,last:*mut {type.Rust})->i32;"));
        var foreignChecks=string.Join("\n",Types.Select((type,index)=>$"{{let value:{type.Rust}={type.RustValue};assert_eq!(echo{index}(value),value);let mut output:{type.Rust}=0;write{index}(value,&mut output);assert_eq!(output,value);"+
            $"let source=[1 as {type.Rust},value];let mut destination=[0 as {type.Rust};2];let mut last:{type.Rust}=0;assert_eq!(copy{index}(source.as_ptr(),2,destination.as_mut_ptr(),2,&mut last),2);assert_eq!(destination,source);assert_eq!(last,value);}}"));
        await File.WriteAllTextAsync(foreign,"#[link(name=\"consumer\")]extern \"C\"{fn run()->i32;"+declarations+"}fn main(){unsafe{assert_eq!(run(),0);"+foreignChecks+"}println!(\"0\");}");
        var executable=Path.Combine(directory.Path,"consumer-check.exe");
        var foreignBuild=await ProcessRunner.RunAsync("rustc",["--edition=2021","-C","opt-level=1","-C","panic=abort","-L","native="+directory.Path,foreign,"-o",executable],TimeSpan.FromSeconds(25));
        Assert.True(foreignBuild.ExitCode==0,foreignBuild.StandardOutput+foreignBuild.StandardError);
        var result=await ProcessRunner.RunAsync(executable,[],TimeSpan.FromSeconds(5));
        Assert.True(result.ExitCode==0,result.StandardOutput+result.StandardError);
        Assert.Equal("0\n",result.StandardOutput.Replace("\r\n","\n"));
    }
}

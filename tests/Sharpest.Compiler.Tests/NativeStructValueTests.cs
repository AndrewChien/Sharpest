using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class NativeStructValueTests
{
    private static readonly (string Name, string Rust, string Value)[] Types =
    [
        ("byte", "u8", "255"), ("sbyte", "i8", "-123"), ("short", "i16", "-12345"),
        ("ushort", "u16", "65432"), ("char", "u16", "(char)0xd800"),
        ("int", "i32", "-1234567"), ("uint", "u32", "4000000000u"), ("long", "i64", "-5000000000L"),
        ("ulong", "u64", "18000000000000000000UL"), ("nint", "isize", "(nint)(-5000000000L)"),
        ("nuint", "usize", "(nuint)18000000000000000000UL"),
        ("float", "f32", "BitConverter.UInt32BitsToSingle(0x7fc12345u)"), ("double", "f64", "-0.0"),
        ("E0", "u8", "(E0)255"), ("E1", "i8", "(E1)(-123)"), ("E2", "i16", "(E2)(-12345)"),
        ("E3", "u16", "(E3)65432"), ("E4", "i32", "(E4)(-1234567)"), ("E5", "u32", "(E5)4000000000u"),
        ("E6", "i64", "(E6)(-5000000000L)"), ("E7", "u64", "(E7)18000000000000000000UL")
    ];
    private const string Enums = "enum E0:byte{Zero}enum E1:sbyte{Zero}enum E2:short{Zero}enum E3:ushort{Zero}" +
        "enum E4:int{Zero}enum E5:uint{Zero}enum E6:long{Zero}enum E7:ulong{Zero}";
    private const string Imports = "using System;using System.Runtime.InteropServices;";
    public static IEnumerable<object[]> FieldTypes() => Types.Select(type => new object[] { type.Name });

    [Theory]
    [MemberData(nameof(FieldTypes))]
    public void Single_field_structs_use_integer_carriers_for_import_and_export(string field)
    {
        var compilation=Compilation.CreateLibrary(new SourceFile("values.sp",Imports+Enums+
            "[StructLayout(LayoutKind.Sequential)]struct S{public "+field+" Value;}"+"""
            unsafe static class Api {
                [DllImport("fixture.dll",CharSet=CharSet.Unicode)]static extern S EchoNative(S value);
                [DllImport("fixture.dll",CharSet=CharSet.Unicode)]static extern S MakeNative();
                [DllImport("fixture.dll",CharSet=CharSet.Unicode)]static extern void ConsumeNative(S value);
                public static S Echo(S value)=>EchoNative(value);
                public static S Make()=>MakeNative();
                public static void Consume(S value)=>ConsumeNative(value);
            }
            """));
        Assert.True(compilation.Success,string.Join(Environment.NewLine,compilation.Diagnostics));
        var symbol=Assert.Single(compilation.Hir!.Types,type=>type.Name=="S");
        var carrier="i"+TargetLayout.Get(symbol).Size*8;
        var ir=compilation.EmitLibraryLlvm([new("echo","Api.Echo"),new("make","Api.Make"),new("consume","Api.Consume")]);
        Assert.Contains($"define {carrier} @sharpest_export_echo({carrier} %a0)",ir);
        Assert.Contains($"define {carrier} @sharpest_export_make()",ir);
        Assert.Contains($"define void @sharpest_export_consume({carrier} %a0)",ir);
        Assert.Contains($"call {carrier} %callee({carrier} %a0_bits)",ir);
        Assert.Contains($"call {carrier} %callee()",ir);
        Assert.Contains($"call void %callee({carrier} %a0_bits)",ir);
        Assert.DoesNotContain("sret(",ir);
        Assert.DoesNotContain("@HeapAlloc",ir);
    }

    [Theory]
    [InlineData(3)]
    [InlineData(6)]
    [InlineData(12)]
    [InlineData(16)]
    [InlineData(24)]
    [InlineData(32)]
    public void Other_sizes_use_aligned_caller_copies_and_hidden_result_buffers(int size)
    {
        var fields=string.Concat(Enumerable.Range(0,size).Select(index=>$"public byte F{index};"));
        var compilation=Compilation.CreateLibrary(new SourceFile("sizes.sp",Imports+
            "[StructLayout(LayoutKind.Sequential)]struct S{"+fields+"}"+"""
            unsafe static class Api {
                [DllImport("fixture.dll")]static extern S EchoNative(S first,S second);
                public static S Echo(S first,S second)=>EchoNative(first,second);
            }
            """));
        Assert.True(compilation.Success,string.Join(Environment.NewLine,compilation.Diagnostics));
        var symbol=Assert.Single(compilation.Hir!.Types,type=>type.Name=="S");
        var type=$"%t{symbol.Id}";
        var ir=compilation.EmitLibraryLlvm([new("echo","Api.Echo")]);
        Assert.Equal(size,TargetLayout.Get(symbol).Size);
        Assert.Contains($"define void @sharpest_export_echo(ptr sret({type}) align 1 %return, ptr %a0, ptr %a1)",ir);
        Assert.Contains($"%a0_copy = alloca {type}, align 16",ir);
        Assert.Contains($"%a1_copy = alloca {type}, align 16",ir);
        Assert.Contains($"call void %callee(ptr sret({type}) align 1 %return, ptr %a0_copy, ptr %a1_copy)",ir);
        Assert.DoesNotContain("byval(",ir);
        Assert.DoesNotContain("@HeapAlloc",ir);
    }

    [Fact]
    public void Nested_padding_uses_total_layout_size_and_does_not_change_nominal_entry_contracts()
    {
        var source=Imports+"""
            [StructLayout(LayoutKind.Sequential)]struct Header{public byte Tag;public ushort Kind;}
            [StructLayout(LayoutKind.Sequential)]struct S{public Header Header;public uint Count;}
            [StructLayout(LayoutKind.Sequential)]struct Other{public Header Header;public uint Count;}
            unsafe static class Api {
                [DllImport("fixture.dll",EntryPoint="echo")]static extern S EchoNative(S value);
                public static S Echo(S value)=>EchoNative(value);
            }
            """;
        var compilation=Compilation.CreateLibrary(new SourceFile("nested.sp",source));
        Assert.True(compilation.Success,string.Join(Environment.NewLine,compilation.Diagnostics));
        Assert.Contains("define i64 @sharpest_export_echo(i64 %a0)",compilation.EmitLibraryLlvm([new("echo","Api.Echo")]));
        foreach(var declaration in new[]{"S Read(Other value)","Other Read(S value)"})
        {
            var conflicting=Compilation.CreateLibrary(new SourceFile("conflict.sp",source+
                "static class Conflict{[DllImport(\"fixture.dll\",EntryPoint=\"echo\")]static extern "+declaration+";}"));
            Assert.Contains(conflicting.Diagnostics,diagnostic=>diagnostic.Code=="SHP3072");
        }
    }

    [Theory]
    [InlineData("void Read(S value)")]
    [InlineData("S Read()")]
    public void Value_parameters_and_results_with_nested_char_require_unicode(string declaration)
    {
        var compilation=Compilation.CreateLibrary(new SourceFile("char.sp",Imports+
            "[StructLayout(LayoutKind.Sequential)]struct Inner{public char Unit;}"+
            "[StructLayout(LayoutKind.Sequential)]struct S{public Inner Inner;}"+
            "static class Api{[DllImport(\"fixture.dll\")]static extern "+declaration+";}"));
        Assert.Contains(compilation.Diagnostics,diagnostic=>diagnostic.Code=="SHP3072");
    }

    [Theory]
    [InlineData("unsafe static int Main(){S value;Read(value);return 0;}","SHP2001")]
    [InlineData("static int Main(){S value=default;Read(value);return 0;}","SHP3072")]
    public void Value_calls_keep_definite_assignment_and_unsafe_requirements(string body,string code)
    {
        var compilation=Compilation.Create(new SourceFile("invalid.sp",Imports+
            "[StructLayout(LayoutKind.Sequential)]struct S{public int Value;}"+
            "static class Program{[DllImport(\"fixture.dll\")]static extern S Read(S value);"+body+"}"));
        Assert.Contains(compilation.Diagnostics,diagnostic=>diagnostic.Code==code);
    }

    [WindowsTheory]
    [InlineData(true)]
    public async Task Rust_roundtrip_checks_all_carriers_large_values_snapshots_and_hidden_return_register(bool optimize)
    {
        using var directory=new TestDirectory();
        var inputs=Path.Combine(AppContext.BaseDirectory,"TestInputs","NativeStructValues");
        var model=await File.ReadAllTextAsync(Path.Combine(inputs,"Api.sp"));
        var fixture=await File.ReadAllTextAsync(Path.Combine(inputs,"math.rs"));
        var consumer=await File.ReadAllTextAsync(Path.Combine(inputs,"consumer.rs"));
        var structures=string.Concat(Types.Select((type,index)=>$"[StructLayout(LayoutKind.Sequential)]struct S{index}{{public {type.Name} Value;}}"));
        var imports=string.Concat(Types.Select((_,index)=>$"[DllImport(\"value_math.dll\",EntryPoint=\"width_{index}\",CharSet=CharSet.Unicode)]static extern S{index} Read{index}(S{index} value);"));
        var exports=new List<NativeExport>{new("sharp_tiny","Sharpest.NativeValues.Api.EchoTiny"),new("sharp_packet","Sharpest.NativeValues.Api.EchoPacket"),
            new("snapshot","Sharpest.NativeValues.Api.Snapshot"),new("sharp_mix","Sharpest.NativeValues.Api.Mix"),new("run","Program.Run"),new("probe_export","Probe.Run")};
        var methods=string.Concat(Types.Select((_,index)=>$"public static S{index} Echo{index}(S{index} value)=>Read{index}(value);"));
        var checks=string.Concat(Types.Select((type,index)=>
        {
            exports.Add(new("value_"+index,"Widths.Echo"+index));
            var actual=type.Name=="float" ? "BitConverter.SingleToUInt32Bits(result.Value)" : type.Name=="double" ? "BitConverter.DoubleToUInt64Bits(result.Value)" : "result.Value";
            var expected=type.Name=="float" ? "0x7fc12345u" : type.Name=="double" ? "0x8000000000000000UL" : type.Value;
            return $"{{S{index} result=Echo{index}(new(){{Value={type.Value}}});if({actual}!={expected})return {index+20};}}";
        }));
        var rustTypes=string.Join(Environment.NewLine,Types.Select((type,index)=>
            $"#[repr(C)]#[derive(Clone,Copy)]struct S{index}{{value:{type.Rust}}}\n#[no_mangle]extern \"C\" fn width_{index}(value:S{index})->S{index}{{value}}"));
        var rustImports=string.Concat(Types.Select((_,index)=>$"fn value_{index}(value:S{index})->S{index};"));
        var rustChecks=string.Concat(Types.Select((type,index)=>
        {
            var literal=type.Name=="float" ? "f32::from_bits(0x7fc12345)" : type.Name=="double" ? "f64::from_bits(0x8000000000000000)" : type.Name=="char" ? "0xd800" :
                type.Value.Contains("5000000000") ? "-5000000000" : type.Value.Contains("18000000000000000000") ? "18000000000000000000" :
                type.Value.Contains("4000000000") ? "4000000000" : type.Value.Contains("65432") ? "65432" : type.Value.Contains("1234567") ? "-1234567" :
                type.Value.Contains("12345") ? "-12345" : type.Value.Contains("123") ? "-123" : "255";
            var bits=type.Name is "float" or "double" ? ".to_bits()" : "";
            return $"{{let value=S{index}{{value:{literal}}};let result=value_{index}(value);assert_eq!(result.value{bits},value.value{bits});}}";
        }));
        foreach(var size in new[]{3,6,12,16,24,32})
        {
            structures+=$"[StructLayout(LayoutKind.Sequential)]struct Shape{size}{{"+string.Concat(Enumerable.Range(0,size).Select(index=>$"public byte F{index};"))+"}";
            imports+=$"[DllImport(\"value_math.dll\",EntryPoint=\"shape_{size}\")]static extern Shape{size} ReadShape{size}(Shape{size} value);";
            methods+=$"public static Shape{size} Shape{size}(Shape{size} value)=>ReadShape{size}(value);";
            var initial=string.Join(",",Enumerable.Range(0,size).Select(index=>$"F{index}={index+1}"));
            checks+=$"{{Shape{size} result=Shape{size}(new(){{{initial}}});if(result.F0!={1^0x5a} || result.F{size-1}!={size^0xa5})return {size+50};}}";
            rustTypes+=$"\n#[repr(C)]#[derive(Clone,Copy)]struct Shape{size}{{bytes:[u8;{size}]}}\n#[no_mangle]extern \"C\" fn shape_{size}(mut value:Shape{size})->Shape{size}{{value.bytes[0]^=0x5a;value.bytes[{size-1}]^=0xa5;value}}";
            rustImports+=$"fn shape_value_{size}(value:Shape{size})->Shape{size};";
            rustChecks+=$"{{let bytes=std::array::from_fn(|i|(i+1)as u8);let result=shape_value_{size}(Shape{size}{{bytes}});let mut expected=bytes;expected[0]^=0x5a;expected[{size-1}]^=0xa5;assert_eq!(result.bytes,expected);}}";
            exports.Add(new("shape_value_"+size,"Widths.Shape"+size));
        }
        var source=Imports+"using Sharpest.NativeValues;"+Enums+structures+"unsafe static class Widths{"+imports+methods+"public static int Run(){"+checks+"return 0;}}"+"""
            unsafe static class Probe {
                [DllImport("value_math.dll",EntryPoint="probe",CharSet=CharSet.Unicode)]static extern Packet Native(Packet value,Packet other,ref Packet target);
                public static Packet Run(Packet value,Packet other,ref Packet target)=>Native(value,other,ref target);
                public static int Check(){Packet value=new(){Stamp=7};Packet result=Run(value,value,ref value);return result.Stamp==7 && value.Stamp==99 ? 0 : 90;}
            }
            static class Program {
                public static int Run(){int result=Api.Run();if(result!=0)return result;result=Widths.Run();return result==0 ? Probe.Check() : result;}
                static int Main(){int result=Run();Console.WriteLine(result);return result;}
            }
            """;
        fixture+=rustTypes+"""

            // Raw Win64 ABI probe: large by-value arguments are independent aligned caller copies.
            #[no_mangle]pub unsafe extern "C" fn probe(value:*mut Packet,other:*mut Packet,target:*mut Packet)->Packet {
                assert_eq!((value as usize | other as usize)&15,0);
                assert!(value!=other && value!=target && other!=target);
                assert_eq!(((*value).stamp,(*other).stamp),(7,7));
                let saved=*value;(*value).stamp=55;(*other).stamp=66;(*target).stamp=99;saved
            }
            """;
        var rustFile=Path.Combine(directory.Path,"math.rs");
        await File.WriteAllTextAsync(rustFile,fixture);
        var rustBuild=await ProcessRunner.RunAsync("rustc",["--edition=2021","--crate-type=cdylib","-C","opt-level=1","-C","panic=abort",rustFile,"-o",Path.Combine(directory.Path,"value_math.dll")],TimeSpan.FromSeconds(25));
        Assert.True(rustBuild.ExitCode==0,rustBuild.StandardOutput+rustBuild.StandardError);
        var compilation=Compilation.Create(new SourceFile(Path.Combine(directory.Path,"Api.sp"),model),new SourceFile(Path.Combine(directory.Path,"entry.sp"),source));
        Assert.True(compilation.Success,string.Join(Environment.NewLine,compilation.Diagnostics));
        var interpreted=compilation.InterpretWithResources();
        Assert.Equal(0,interpreted.ExitCode);
        Assert.Equal("0",interpreted.StandardOutput.Trim());
        Assert.Equal(interpreted.AllocationCount,interpreted.DropCount);
        await NativeBuild.BuildLibraryAsync(compilation,Path.Combine(directory.Path,"values.dll"),exports,optimize).WaitAsync(TimeSpan.FromSeconds(30));
        consumer=consumer.Replace("assert_eq!(run(), 0);","assert_eq!(run(), 0);check_widths();",StringComparison.Ordinal);
        consumer+="#[link(name=\"values\")]extern \"C\"{"+rustImports+"""
            #[link_name="sharp_packet"]fn raw_packet(output:*mut Packet,value:Packet)->*mut Packet;
            fn probe_export(value:Packet,other:Packet,target:*mut Packet)->Packet;
            }
            unsafe fn check_widths(){
                let mut output=std::mem::MaybeUninit::<Packet>::uninit();
                let address=output.as_mut_ptr();assert_eq!(raw_packet(address,make_packet()),address);
                assert_eq!(output.assume_init().stamp,-5000000000);
                let mut value=make_packet();value.stamp=7;
                let result=probe_export(value,value,&mut value);assert_eq!((result.stamp,value.stamp),(7,99));
            """+rustChecks+"}";
        var consumerFile=Path.Combine(directory.Path,"consumer.rs");
        await File.WriteAllTextAsync(consumerFile,consumer);
        var executable=Path.Combine(directory.Path,"consumer.exe");
        var build=await ProcessRunner.RunAsync("rustc",["--edition=2021","-C","opt-level=1","-C","panic=abort","-L","native="+directory.Path,consumerFile,"-o",executable],TimeSpan.FromSeconds(25));
        Assert.True(build.ExitCode==0,build.StandardOutput+build.StandardError);
        var run=await ProcessRunner.RunAsync(executable,[],TimeSpan.FromSeconds(5));
        Assert.True(run.ExitCode==0,run.StandardOutput+run.StandardError);
        Assert.Equal("ok",run.StandardOutput.Trim());
    }
}

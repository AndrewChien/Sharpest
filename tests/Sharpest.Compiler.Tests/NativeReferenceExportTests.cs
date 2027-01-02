using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class NativeReferenceExportTests
{
    private static readonly (string Name, string Rust, string Value, string Llvm, int Size)[] Types =
    [
        ("byte", "u8", "255", "i8", 1), ("sbyte", "i8", "-123", "i8", 1),
        ("short", "i16", "-12345", "i16", 2), ("ushort", "u16", "65432", "i16", 2),
        ("char", "u16", "0xd800", "i16", 2), ("int", "i32", "-1234567", "i32", 4),
        ("uint", "u32", "4000000000", "i32", 4), ("long", "i64", "-5000000000", "i64", 8),
        ("ulong", "u64", "18000000000000000000", "i64", 8),
        ("nint", "isize", "-5000000000", "i64", 8), ("nuint", "usize", "18000000000000000000", "i64", 8),
        ("float", "f32", "f32::from_bits(0x7fc12345)", "float", 4),
        ("double", "f64", "f64::from_bits(0x8000000000000000)", "double", 8),
        ("E0", "u8", "255", "i8", 1), ("E1", "i8", "-123", "i8", 1),
        ("E2", "i16", "-12345", "i16", 2), ("E3", "u16", "65432", "i16", 2),
        ("E4", "i32", "-1234567", "i32", 4), ("E5", "u32", "4000000000", "i32", 4),
        ("E6", "i64", "-5000000000", "i64", 8), ("E7", "u64", "18000000000000000000", "i64", 8)
    ];
    private const string Enums = "enum E0:byte{Zero}enum E1:sbyte{Zero}enum E2:short{Zero}enum E3:ushort{Zero}" +
        "enum E4:int{Zero}enum E5:uint{Zero}enum E6:long{Zero}enum E7:ulong{Zero}";

    public static IEnumerable<object[]> ScalarTypes() => Types.Select(type => new object[] { type.Name, type.Llvm, type.Size });

    [Theory]
    [MemberData(nameof(ScalarTypes))]
    public void Reference_exports_pass_original_addresses_after_shape_and_alias_checks(string type, string llvm, int size)
    {
        var compilation = Compilation.CreateLibrary(new SourceFile("references.sp", Enums +
            $"static class Api{{public static {type} Exchange(scoped in {type} input,scoped ref {type} target,out {type} previous)" +
            "{previous=target;target=input;return previous;}}"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var ir = compilation.EmitLibraryLlvm([new("exchange", "Api.Exchange")]);
        var wrapper = ir[ir.IndexOf($"define {llvm} @sharpest_export_exchange", StringComparison.Ordinal)..];
        Assert.StartsWith($"define {llvm} @sharpest_export_exchange(ptr %a0, ptr %a1, ptr %a2)", wrapper);
        Assert.Contains("icmp eq ptr %a0, null", wrapper);
        Assert.Contains("icmp eq ptr %a1, null", wrapper);
        Assert.Contains($"and i64 %a0_address, {size - 1}", wrapper);
        Assert.Contains($"and i64 %a1_address, {size - 1}", wrapper);
        Assert.Contains($"%a0_range_bytes = add i64 0, {size}", wrapper);
        Assert.Contains($"%a1_range_bytes = add i64 0, {size}", wrapper);
        Assert.Contains("%a0_range_wraps", wrapper);
        Assert.Contains("%a1_range_wraps", wrapper);
        Assert.Contains("%a0_a1_overlap", wrapper);
        Assert.Contains($"%a2_output = alloca {llvm}, align {size}", wrapper);
        Assert.Contains("(ptr %a0, ptr %a1, ptr %a2_output)", wrapper);
        Assert.DoesNotContain("%a0_output", wrapper);
        Assert.DoesNotContain("%a1_output", wrapper);
        Assert.DoesNotContain("%a2_range_start", wrapper);
        Assert.DoesNotContain("noalias", wrapper);
        Assert.DoesNotContain("load " + llvm + ", ptr %a0,", wrapper);
        Assert.DoesNotContain("store " + llvm + " %a1", wrapper);
        Assert.DoesNotContain("@HeapAlloc", ir);
    }

    [Fact]
    public void Reference_and_view_checks_compare_bytes_and_allow_shared_readonly_inputs()
    {
        var compilation = Compilation.CreateLibrary(new SourceFile("ranges.sp", """
            using System;
            static class Api {
                public static void Run(in long first, in long second, ReadOnlySpan<byte> source,
                    ref short target, Span<int> destination, out byte output) {
                    target = (short)(first + second + source.Length);
                    output = (byte)destination.Length;
                }
            }
            """));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var ir = compilation.EmitLibraryLlvm([new("run", "Api.Run")]);
        var wrapper = ir[ir.IndexOf("define void @sharpest_export_run", StringComparison.Ordinal)..];
        foreach (var pair in new[] { "0_a3", "0_a4", "1_a3", "1_a4", "2_a3", "2_a4", "3_a4" })
            Assert.Contains($"%a{pair}_overlap", wrapper);
        foreach (var pair in new[] { "0_a1", "0_a2", "1_a2" })
            Assert.DoesNotContain($"%a{pair}_overlap", wrapper);
        Assert.Contains("%a0_range_bytes = add i64 0, 8", wrapper);
        Assert.Contains("%a3_range_bytes = add i64 0, 2", wrapper);
        Assert.Contains("%a2_range_bytes = mul i64 %a2_range_length, 1", wrapper);
        Assert.Contains("%a4_range_bytes = mul i64 %a4_range_length, 4", wrapper);
        Assert.Contains("%a2_a3_nonempty = and i1 %a2_nonempty, true", wrapper);
        Assert.DoesNotContain("%a5_range_start", wrapper);
        Assert.True(wrapper.IndexOf("label %invalid", StringComparison.Ordinal) < wrapper.IndexOf("call void @s", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("in bool")]
    [InlineData("ref bool")]
    [InlineData("in int?")]
    [InlineData("ref long?")]
    [InlineData("in Pair")]
    [InlineData("ref Pair")]
    [InlineData("in int[]")]
    [InlineData("ref int[]")]
    [InlineData("in string")]
    [InlineData("ref string")]
    public void Unsupported_reference_storage_still_requires_a_separate_abi_contract(string parameter)
    {
        var compilation = Compilation.CreateLibrary(new SourceFile("invalid.sp",
            "struct Pair{public int Value;}static class Api{public static void Run(" + parameter + " value){}}"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Throws<ArgumentException>(() => compilation.EmitLibraryLlvm([new("run", "Api.Run")]));
    }

    [Fact]
    public void Reference_returns_do_not_become_exportable()
    {
        var compilation = Compilation.CreateLibrary(new SourceFile("invalid.sp",
            "static class Api{public static ref int Run(ref int value)=>ref value;}"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Throws<ArgumentException>(() => compilation.EmitLibraryLlvm([new("run", "Api.Run")]));
    }

    [WindowsTheory]
    [InlineData(true)]
    public async Task Rust_consumer_checks_reference_bits_alias_rules_and_entry_guards(bool optimize)
    {
        var exchanges = string.Join("", Types.Select((type, index) =>
            $"public static {type.Name} Exchange{index}(in {type.Name} input,ref {type.Name} target,out {type.Name} previous)" +
            "{previous=target;target=input;return previous;}"));
        var source = "using System;" + Enums + "static class Api{" + exchanges + """
            public static long Shared(in long first,in long second,ReadOnlySpan<long> data) => first+second+data[0];
            public static void Narrow(in long input,ref short target) {target=(short)input;}
            public static void Refs(ref long first,ref long second) {first=3;second=4;}
            public static int View(ref long target,ReadOnlySpan<byte> source) {target=source.Length;return source.Length;}
            public static void Writable(in int input,Span<byte> destination) {if(destination.Length>0)destination[0]=(byte)input;}
            public static double Mixed(in double input,float scale,ref double total,ReadOnlySpan<int> values,
                Span<byte> destination,out double previous) {
                previous=total;total+=input*scale+values[0];destination[0]=(byte)values.Length;return total;
            }
            public static void Unused(in long input,ref long target) {target=9;}
            public static void Small(in byte input,ref byte target) {target=input;}
            public static void Single(ref byte target) {target=1;}
            }
            static class Program {
                static int Main() {
                    long input=11;long target=7;
                    if(Api.Exchange7(in input,ref target,out long previous)!=7 || previous!=7 || target!=11)return 1;
                    long[] data={3};
                    return Api.Shared(in data[0],in data[0],data)==9 ? 0 : 2;
                }
            }
            """;
        var compilation = Compilation.Create(new SourceFile("references.sp", source));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var interpreted = compilation.InterpretWithResources();
        Assert.Equal(0, interpreted.ExitCode);
        Assert.Equal(interpreted.AllocationCount, interpreted.DropCount);
        using var directory = new TestDirectory();
        var exports = Types.Select((_, index) => new NativeExport($"exchange{index}", $"Api.Exchange{index}")).ToList();
        exports.AddRange(new[] { "Shared", "Narrow", "Refs", "View", "Writable", "Mixed", "Unused", "Small", "Single" }
            .Select(name => new NativeExport(name.ToLowerInvariant(), "Api." + name)));
        await NativeBuild.BuildLibraryAsync(compilation, Path.Combine(directory.Path, "references.dll"), exports, optimize)
            .WaitAsync(TimeSpan.FromSeconds(30));
        var declarations = string.Join("\n", Types.Select((type, index) =>
            $"fn exchange{index}(input:*const {type.Rust},target:*mut {type.Rust},previous:*mut {type.Rust})->{type.Rust};"));
        var checks = string.Join("\n", Types.Select((type, index) =>
        {
            var bits = type.Rust is "f32" or "f64" ? ".to_bits()" : "";
            return $"{{let input:{type.Rust}={type.Value};let mut target=0 as {type.Rust};let mut previous=0 as {type.Rust};" +
                $"let result=exchange{index}(&input,&mut target,&mut previous);assert_eq!(result{bits},(0 as {type.Rust}){bits});" +
                $"assert_eq!(previous{bits},(0 as {type.Rust}){bits});assert_eq!(target{bits},input{bits});" +
                $"let address=&mut target as *mut {type.Rust};let result=exchange{index}(&input,address,address);" +
                $"assert_eq!(result{bits},input{bits});assert_eq!(target{bits},input{bits});}}";
        }));
        var rust = """
            #[link(name="references")]
            extern "C" {
            DECLARATIONS
            fn shared(first:*const i64,second:*const i64,data:*const i64,length:i32)->i64;
            fn narrow(input:*const i64,target:*mut i16);
            fn refs(first:*mut i64,second:*mut i64);
            fn view(target:*mut i64,source:*const u8,length:i32)->i32;
            fn writable(input:*const i32,destination:*mut u8,length:i32);
            fn mixed(input:*const f64,scale:f32,total:*mut f64,values:*const i32,length:i32,
                destination:*mut u8,capacity:i32,previous:*mut f64)->f64;
            fn unused(input:*const i64,target:*mut i64);
            fn small(input:*const u8,target:*mut u8);
            fn single(target:*mut u8);
            }
            fn main() { unsafe {
                let mode=std::env::args().nth(1).unwrap_or_default();
                if !mode.is_empty() {
                    let mut data=[11i64,22,33,44];let p=data.as_mut_ptr();
                    match mode.as_str() {
                        "null-in" => unused(std::ptr::null(),p),
                        "null-ref" => unused(p,std::ptr::null_mut()),
                        "unaligned-in" => unused((p as *const u8).add(1) as *const i64,p.add(1)),
                        "unaligned-ref" => unused(p,(p as *mut u8).add(9) as *mut i64),
                        "ref-in" => unused(p,p),
                        "ref-ref" => refs(p,p),
                        "partial" => narrow(p,(p as *mut u8).add(2) as *mut i16),
                        "ref-view" => {view(p,(p as *const u8).add(7),1);},
                        "in-writable" => writable(p as *const i32,(p as *mut u8).add(3),1),
                        "negative-view" => {view(p,p.add(1) as *const u8,-1);},
                        "null-view" => {view(p,std::ptr::null(),1);},
                        "wrap-ref" => single(usize::MAX as *mut u8),
                        "wrap-in" => small(usize::MAX as *const u8,p as *mut u8),
                        "wrap-view" => {view(p,usize::MAX as *const u8,2);},
                        "late-null-out" => {mixed(8 as *const f64,1.0,16 as *mut f64,
                            24 as *const i32,1,32 as *mut u8,1,std::ptr::null_mut());},
                        _=>panic!("unknown test"),
                    }
                    panic!("invalid call returned");
                }
                CHECKS
                let mut adjacent=[5i64,9];let p=adjacent.as_mut_ptr();
                assert_eq!(exchange7(p,p.add(1),p.add(1)),9);
                assert_eq!(adjacent,[5,9]); // out copies the old target after the direct ref write.
                assert_eq!(shared(p,p,p,2),15);
                assert_eq!(view(p,p as *const u8,0),0);
                assert_eq!(view(p,std::ptr::null(),0),0);
                refs(p,p.add(1));assert_eq!(adjacent,[3,4]);
                let input=2.5f64;let mut total=7f64;let values=[2i32,9];
                let mut destination=[0u8;2];let mut previous=0f64;
                assert_eq!(mixed(&input,2.0,&mut total,values.as_ptr(),2,destination.as_mut_ptr(),2,&mut previous),14.0);
                assert_eq!(total,14.0);assert_eq!(previous,7.0);assert_eq!(destination,[2,0]);
                let wide=0x1122334455667788i64;let mut narrow_value=0i16;
                narrow(&wide,&mut narrow_value);assert_eq!(narrow_value,0x7788);
                // Shared readonly inputs may refer to the same storage.
                assert_eq!(shared(&wide,&wide,&wide,1),wide*3);
                let mut two=[7u8,11];let p=two.as_mut_ptr();small(p,p.add(1));assert_eq!(two,[7,7]);
            } println!("ok");}
            """;
        var rustFile = Path.Combine(directory.Path, "consumer.rs");
        await File.WriteAllTextAsync(rustFile, rust.Replace("DECLARATIONS", declarations).Replace("CHECKS", checks));
        var executable = Path.Combine(directory.Path, "consumer.exe");
        var build = await ProcessRunner.RunAsync("rustc",
            ["--edition=2021", "-C", "opt-level=1", "-C", "panic=abort", "-L", "native=" + directory.Path, rustFile, "-o", executable],
            TimeSpan.FromSeconds(25));
        Assert.True(build.ExitCode == 0, build.StandardOutput + build.StandardError);
        var result = await ProcessRunner.RunAsync(executable, [], TimeSpan.FromSeconds(5));
        Assert.True(result.ExitCode == 0, result.StandardOutput + result.StandardError);
        Assert.Equal("ok\n", result.StandardOutput.Replace("\r\n", "\n"));
        foreach (var mode in new[] { "null-in", "null-ref", "unaligned-in", "unaligned-ref", "ref-in", "ref-ref",
            "partial", "ref-view", "in-writable", "negative-view", "null-view", "wrap-ref", "wrap-in", "wrap-view", "late-null-out" })
        {
            var rejected = await ProcessRunner.RunAsync(executable, [mode], TimeSpan.FromSeconds(5));
            Assert.True(rejected.ExitCode == 70, mode + ": " + rejected.ExitCode + "\n" + rejected.StandardOutput + rejected.StandardError);
        }
    }
}

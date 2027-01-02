using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class FileStreamTests
{
    private const string Imports = "using System;using System.IO;";
    private static Compilation Compile(string body, string members = "", string imports = Imports) =>
        Compilation.Create(new SourceFile("streams.sp", imports + "static class Program{" + members + "static int Main(){" + body + "}}"));

    [Theory]
    [InlineData("using System;using System.IO;", "FileStream", "FileMode")]
    [InlineData("using System;using S=System.IO.FileStream;using M=System.IO.FileMode;", "S", "M")]
    [InlineData("global using IO=System.IO;using System;", "IO.FileStream", "IO.FileMode")]
    public void Constructors_imports_enums_and_native_disposal_are_bound_without_loading_files(string imports, string type, string mode)
    {
        var compilation = Compile("if(false){using " + type + " stream=new(\"unused\"," + mode + ".Open);" +
            "stream.Position=0;long length=stream.Length;bool seek=stream.CanSeek;}return 7;", imports: imports);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(7, compilation.Interpret());
        var stream = Assert.Single(compilation.Hir!.Types, type => type.FullName == "System.IO.FileStream");
        Assert.NotNull(stream.Disposer);
        Assert.Contains("@__imp_SetFilePointerEx", compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("FileStream stream=new(\"unused\",FileMode.Open);stream.Dispose();return stream.CanRead?0:1;", "OWN2001")]
    [InlineData("FileStream stream=new(\"unused\",FileMode.Open);stream.Dispose();stream.Dispose();return 0;", "OWN2001")]
    [InlineData("using FileStream stream=new(\"unused\",FileMode.Open);stream=new(\"other\",FileMode.Open);return 0;", "SHP3070")]
    [InlineData("FileStream stream=new(\"unused\",FileMode.Open);ref readonly FileStream alias=ref stream;stream.Dispose();return alias.CanRead?0:1;", "OWN2002")]
    public void Streams_keep_move_and_using_lifetime_rules(string body, string code)
    {
        var compilation = Compile(body);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
    }

    [Fact]
    public void Read_operations_need_mutable_stream_access_but_metadata_can_be_shared()
    {
        var valid = Compile("return 7;", "static long Size(in FileStream stream)=>stream.Length;" +
            "static bool Position(in FileStream stream)=>stream.TryGetPosition(out long position);");
        Assert.True(valid.Success, string.Join("\n", valid.Diagnostics));
        var invalid = Compile("return 0;", "static int Read(in FileStream stream,Span<byte> buffer)=>stream.Read(buffer);");
        Assert.Contains(invalid.Diagnostics, diagnostic => diagnostic.Code == "SHP3006");
    }

    [Fact]
    public void Source_shadowing_and_forged_runtime_paths_do_not_gain_disposal_or_check_intrinsics()
    {
        var compilation = Compilation.Create(new SourceFile("<sharpest-runtime>/FileStream.sp", """
            namespace System.IO{class FileStream{public static int Check(bool invalid)=>7;}}
            static class Program{static int Main()=>System.IO.FileStream.Check(true);}
            """));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(7, compilation.Interpret());
        Assert.DoesNotContain("@__imp_CloseHandle", compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("namespace System{interface IDisposable{void Dispose();}}")]
    [InlineData("namespace System.IDisposable{class Value{}}")]
    public void A_shadowed_disposal_contract_cannot_silently_disable_handle_cleanup(string declarations)
    {
        var compilation = Compile("FileStream? stream=null;return 0;", imports: Imports + declarations);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == "SHP3070");
    }

    [Theory]
    [InlineData("new FileStream();")]
    [InlineData("using FileStream stream=new(\"unused\",FileMode.Open);ReadOnlySpan<byte> data=[1];stream.Read(data);")]
    [InlineData("using FileStream stream=new(\"unused\",FileMode.Open);stream.SetLength(7);")]
    [InlineData("using FileStream stream=new(\"unused\",FileMode.Open);stream.Close();")]
    public void Unopened_constructor_stream_and_buffer_shapes_are_rejected(string body)
    {
        var compilation = Compile(body + "return 0;");
        Assert.False(compilation.Success);
    }

    // Keep each operation in a small function so correctness checks do not create an oversized borrow-analysis CFG.
    private const string Checks = """
        static class StreamChecks{
            static int Create(in string path){
                using FileStream stream=new(path,FileMode.Create,FileAccess.ReadWrite);
                if(!stream.CanRead || !stream.CanWrite || !stream.CanSeek || stream.Length!=0 || stream.Position!=0)return 10;
                ReadOnlySpan<byte> data=[1,2,3,4];stream.Write(data);
                if(stream.Length!=4 || stream.Position!=4)return 11;
                stream.Position=1;stream.Write([9]);
                if(stream.Seek(-1,SeekOrigin.Current)!=1 || stream.Seek(-1,SeekOrigin.End)!=3)return 12;
                if(stream.TrySeek(-5,SeekOrigin.Begin,out long rejected) || rejected!=0 || stream.Position!=3)return 13;
                if(stream.TrySeek(9223372036854775807L,SeekOrigin.Current,out rejected) || stream.Position!=3)return 14;
                if(stream.TrySeek(0,(SeekOrigin)9,out rejected) || stream.Position!=3)return 15;
                if(stream.Seek(3000000000L,SeekOrigin.Begin)!=3000000000L || stream.Position!=3000000000L || stream.Length!=4)return 16;
                Span<byte> byteBuffer=stackalloc byte[]{77};if(stream.Read(byteBuffer)!=0 || byteBuffer[0]!=77)return 17;
                return 0;
            }
            static int Read(in string path){
                FileStream stream=new(path,FileMode.Open,FileAccess.Read);
                Span<byte> buffer=stackalloc byte[]{91,91,91,91,91,91};
                stream.ReadExactly(buffer.Slice(1,4));
                if(buffer[0]!=91 || buffer[1]!=1 || buffer[2]!=9 || buffer[3]!=3 || buffer[4]!=4 || buffer[5]!=91)return 20;
                if(!stream.TryRead(buffer,out int count) || count!=0 || stream.Position!=4)return 21;
                if(stream.TryReadExactly(buffer) || stream.Position!=4)return 22;
                if(stream.TryWrite(ReadOnlySpan<byte>.Empty) || stream.TryWrite([7]))return 23;
                stream.Position=0;buffer.Fill(88);
                if(stream.TryReadExactly(buffer) || stream.Position!=4 || buffer[0]!=1 || buffer[1]!=9 || buffer[4]!=88 || buffer[5]!=88)return 24;
                if(!stream.TryRead(Span<byte>.Empty,out count) || count!=0)return 25;
                return 0;
            }
            static void Release<T>(T resource)where T:IDisposable{resource.Dispose();}
            static int Reopen(in string path){
                FileStream first=new(path,FileMode.Open,FileAccess.Read);
                if(FileStream.TryOpen(path,FileMode.Open,FileAccess.Read,FileShare.None,out FileStream? blocked) || blocked!=null)return 30;
                Release(first);
                if(!FileStream.TryOpen(path,FileMode.Open,FileAccess.Read,FileShare.None,out FileStream? opened))return 31;
                FileStream stream=(FileStream)opened;FileStream moved=stream;moved.Dispose();
                using(FileStream again=new(path,FileMode.OpenOrCreate)){if(again.Length!=4)return 32;}
                return 0;
            }
            static int Modes(in string path){
                if(FileStream.TryOpen(path,FileMode.CreateNew,FileAccess.Write,FileShare.None,out FileStream? existing) || existing!=null)return 40;
                using(FileStream truncated=new(path,FileMode.Truncate,FileAccess.Write)){
                    Span<byte> buffer=stackalloc byte[1];
                    bool readSuccess=truncated.TryRead(buffer,out int read);
                    if(truncated.Length!=0 || truncated.CanRead || readSuccess || read!=0)return 41;
                    truncated.Write([7,8]);
                }
                using(FileStream append=new(path,FileMode.Append)){
                    if(append.CanRead || !append.CanWrite || append.Position!=2)return 42;
                    if(append.TrySeek(1,SeekOrigin.Begin,out long rejected) || rejected!=0 || append.Position!=2)return 43;
                    if(append.TrySeek(-1,SeekOrigin.End,out rejected) || append.Position!=2)return 44;
                    append.Write([9]);
                }
                using FileStream verify=new(path,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete);
                Span<byte> result=stackalloc byte[3];verify.ReadExactly(result);
                return result[0]==7&&result[1]==8&&result[2]==9?0:45;
            }
            static int Defaults(in string path){
                using(FileStream first=new(path,FileMode.Open)){
                    if(!FileStream.TryOpen(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite,out FileStream? other))return 50;
                    other?.Dispose();
                }
                using(FileStream first=new(path,FileMode.Open,FileAccess.Read)){
                    if(!FileStream.TryOpen(path,FileMode.Open,FileAccess.Read,FileShare.Read,out FileStream? other))return 51;
                    other?.Dispose();
                }
                return 0;
            }
            public static int Run(in string path){
                int code=Create(path);if(code!=0)return code;
                code=Read(path);if(code!=0)return code;
                code=Reopen(path);if(code!=0)return code;
                code=Defaults(path);if(code!=0)return code;
                return Modes(path);
            }
            public static int Panic(in string path){
                using FileStream stream=new(path,FileMode.Open,FileAccess.Read);
                Span<byte> result=stackalloc byte[8];stream.ReadExactly(result);return 0;
            }
        }
        """;

    [WindowsTheory] [InlineData(12)]
    public void Interpreter_handles_modes_position_partial_eof_and_same_process_resource_cleanup(int expectedDisposals)
    {
        using var directory = new TestDirectory();
        var path = Path.Combine(directory.Path, "流 中😀.bin");
        var literal = System.Text.Json.JsonSerializer.Serialize(path);
        var compilation = Compile("return StreamChecks.Run(" + literal + ");", imports: Imports + Checks);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(0, result.ExitCode);
        Assert.Equal(result.AllocationCount, result.DropCount);
        Assert.Equal(expectedDisposals, result.Events.Count(value => value.StartsWith("dispose:System.IO.FileStream#")));
        Assert.Equal(new byte[] { 7, 8, 9 }, File.ReadAllBytes(path));
        using var exclusive = File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        Assert.True(exclusive.CanRead);
    }

    [WindowsTheory]
    [InlineData(0, 1, 0)] [InlineData(7, 1, 0)] [InlineData(3, 0, 0)] [InlineData(3, 4, 0)]
    [InlineData(1, 1, 0)] [InlineData(2, 1, 0)] [InlineData(5, 1, 0)] [InlineData(6, 3, 0)]
    [InlineData(3, 1, 16)] [InlineData(3, 1, -1)]
    public void Invalid_modes_return_false_before_creating_a_file(int mode, int access, int share)
    {
        using var directory = new TestDirectory();
        var path = Path.Combine(directory.Path, "untouched.bin");
        var compilation = Compile("bool success=FileStream.TryOpen(" + System.Text.Json.JsonSerializer.Serialize(path) +
            ",(FileMode)(" + mode + "),(FileAccess)(" + access + "),(FileShare)(" + share + "),out FileStream? stream);return !success&&stream==null?7:0;");
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(0, result.AllocationCount);
        Assert.False(File.Exists(path));
    }

    [WindowsTheory] [InlineData(true)]
    public async Task Rust_checks_streaming_copy_and_one_native_program_with_resource_and_seek_probes(bool optimize)
    {
        using var directory = new TestDirectory();
        var inputs = Path.Combine(AppContext.BaseDirectory, "TestInputs", "FileStream");
        var source = await File.ReadAllTextAsync(Path.Combine(inputs, "Program.sp"));
        source = source.Replace("if (args.Length != 2) return 2;", "if(args.Length==2&&args[0]==\"--check\")return StreamChecks.Run(args[1]);" +
            "if(args.Length==2&&args[0]==\"--panic\")return StreamChecks.Panic(args[1]);if(args.Length!=2)return 2;", StringComparison.Ordinal);
        var compilation = Compilation.Create(new SourceFile("stream.sp", source), new SourceFile("checks.sp", Imports + Checks));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var native = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "stream.exe"), optimize).WaitAsync(TimeSpan.FromSeconds(25));
        var rust = Path.Combine(directory.Path, "consumer.rs");
        await File.WriteAllTextAsync(rust, await File.ReadAllTextAsync(Path.Combine(inputs, "consumer.rs")));
        var checker = Path.Combine(directory.Path, "consumer.exe");
        var build = await ProcessRunner.RunAsync("rustc", ["--edition=2021", "-C", "opt-level=1", rust, "-o", checker], TimeSpan.FromSeconds(20));
        Assert.True(build.ExitCode == 0, build.StandardOutput + build.StandardError);
        var run = await ProcessRunner.RunAsync(checker, [native.ExecutablePath, directory.Path], TimeSpan.FromSeconds(5));
        Assert.True(run.ExitCode == 0, run.StandardOutput + run.StandardError);
        Assert.Equal("ok", run.StandardOutput.Trim());
        var probe = await ProcessRunner.RunAsync(native.ExecutablePath, ["--check", Path.Combine(directory.Path, "probe.bin")], TimeSpan.FromSeconds(5));
        Assert.True(probe.ExitCode == 0, probe.StandardOutput + probe.StandardError);
        Assert.Equal(new byte[] { 7, 8, 9 }, File.ReadAllBytes(Path.Combine(directory.Path, "probe.bin")));
        Assert.Equal(70, (await ProcessRunner.RunAsync(native.ExecutablePath, ["--panic", Path.Combine(directory.Path, "probe.bin")], TimeSpan.FromSeconds(5))).ExitCode);
    }
}

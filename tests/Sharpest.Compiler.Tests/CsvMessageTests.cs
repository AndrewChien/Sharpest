using System.Text;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class CsvMessageTests
{
    [WindowsTheory]
    [InlineData(false)] [InlineData(true)]
    public async Task Surrogate_error_metadata_survives_but_utf8_message_formatting_is_explicitly_rejected(bool optimize)
    {
        var probe=File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"TestInputs","CsvSplitLine.sp"));
        const string body="""
            static class Program {
                public static int Main() {
                    char[] input={'"','a','"',(char)0xd800};
                    CsvFieldRange[] fields=new CsvFieldRange[2];
                    CsvOptions options=new(){Delimiter=';',QuoteChar='"',EscapeChar='"'};
                    bool overflow;
                    CsvParseError? error;
                    int count=CsvTokenizer.SplitLine(input,fields,in options,7,9,out overflow,out error);
                    if(count!=0||overflow||error is null)return 98;
                    CsvParseError detail=error.Value;
                    if(detail.Code!=2||detail.Position!=4||detail.RecordIndex!=7||detail.LineNumber!=9||detail.ColumnIndex!=0)return 99;
                    FORMAT
                }
            }
            """;
        var metadata=FrontendTests.Compile(probe+body.Replace("FORMAT","return 7;"));
        Assert.True(metadata.Success,string.Join("\n",metadata.Diagnostics));
        Assert.Equal(7,metadata.Interpret());
        Assert.Throws<EncoderFallbackException>(()=>new UTF8Encoding(false,true).GetBytes(
            $"Unexpected character '{(char)0xd800}' after closing quote at position 4."));
        var compilation=FrontendTests.Compile(probe+body.Replace("FORMAT","string text=CsvTokenizer.FormatError(input,in detail);return text.ByteLength;"));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Throws<SharpestPanicException>(()=>compilation.Interpret());
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,"csv-surrogate.exe"),optimize);
        Assert.Equal(70,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }
}

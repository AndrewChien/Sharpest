using Sharpest.Compiler;
using TinyCsvParser.Native;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class CsvInterfaceConversionTests
{
    private static SourceFile[] Inputs =>
    [
        new("parser.sp",File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"TestInputs","Utf16Parser.sp"))),
        new("converters.sp",File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"TestInputs","TinyCsvParser","CsvFieldConverters.sp"))),
        new("kernels.sp",File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"TestInputs","InterfaceConversionKernels.sp")))
    ];

    [Fact]
    public void CSharp_generic_interface_path_matches_original_over_complete_input_domain()
    {
        var result=CsvConversionProbe.Validate(InterfaceConversions.Convert,"CSharp constrained interfaces");
        Assert.Equal(1_021_173,result.Inputs);Assert.Equal(3*result.Inputs,result.Outputs);
    }

    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Native_generic_interface_path_matches_original_and_foreign_aliases(bool optimize)
    {
        var compilation=Compilation.CreateLibrary(Inputs);Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        using var directory=new TestDirectory();var library=await NativeBuild.BuildLibraryAsync(compilation,Path.Combine(directory.Path,"interfaces.dll"),
            [new("convert","InterfaceConversions.Convert"),new("buffer","InterfaceConversions.Buffer")],optimize);
        var result=CsvConversionProbe.Run(library.LibraryPath,optimize?"Interface O2":"Interface O0");
        Assert.Equal(1_021_173,result.Inputs);Assert.Equal(3*result.Inputs,result.Outputs);
        Assert.DoesNotContain(compilation.Hir!.Types,t=>t.IsInterface);
    }

    [Theory] [InlineData("7",true,7)] [InlineData("-2147483648",true,int.MinValue)]
    [InlineData("2147483648",false,0)] [InlineData("",false,0)]
    public void Nonnullable_integer_converter_uses_the_same_generic_contract(string input,bool expected,int value)
    {
        Int32FieldConverter converter=new();
        Assert.Equal(expected,CsvFieldConversion.TryConvert<Int32FieldConverter,int>(in converter,input,out int actual));
        Assert.Equal(value,actual);
    }
}

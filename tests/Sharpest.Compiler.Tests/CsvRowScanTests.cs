using System.Reflection;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class CsvRowScanTests
{
    private static string Kernel=>File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"TestInputs","CsvRowScanKernels.sp"));
    private static readonly Lazy<Delegate> Original=new(()=>{
        var lazy=typeof(CsvFieldTests).GetField("Original",BindingFlags.NonPublic|BindingFlags.Static)!.GetValue(null)!;
        return (Delegate)lazy.GetType().GetProperty("Value")!.GetValue(lazy)!;
    });
    public static IEnumerable<object[]> Cases()=>CsvFieldTests.Cases();
    private static int Mix(int hash,int value)=>unchecked(hash*16777619^value);
    private static string Call(object[] item)
    {
        string input=(string)item[1];char delimiter=(char)item[2],quote=(char)item[3],escape=(char)item[4];
        bool skip=(bool)item[5];int comment=(int)item[6],capacity=(int)item[7];
        var rows=(int[][])Original.Value.DynamicInvoke(input.ToCharArray(),delimiter,quote,escape,skip,comment)!;
        int records=-2128831035,values=-2128831035,scratch=0,saved=0;
        foreach(var row in rows){
            foreach(int value in row.Take(5))records=Mix(records,value);
            int at=5;
            for(int i=0;i<row[4]+2;i++){
                int length=row[at++];if(i<row[4]){saved++;scratch=Math.Max(scratch,length);values=Mix(values,length);}
                for(int j=0;j<length;j++){int value=row[at++];if(i<row[4])values=Mix(values,value);}
            }
            Assert.Equal(row.Length,at);
        }
        return "Run(new char[]{"+string.Join(",",input.Select(c=>"(char)"+(int)c))+"},"+(int)delimiter+","+(int)quote+","+(int)escape+","+(skip?1:0)+","+comment+","+capacity+","+scratch+","+saved+","+Mix(records,values)+")";
    }
    private const string Harness="""
        static class Program{
            static int Run(char[] input,int delimiter,int quote,int escape,int skip,int comment,int ranges,int scratch,int saved,int expected){
                if(CsvRowScan.Scan(input,0,delimiter,quote,escape,skip,comment,ranges,scratch,saved)!=expected)return 1;
                if(CsvRowScan.Scan(input,1,delimiter,quote,escape,skip,comment,ranges,scratch,saved)!=expected)return 2;
                return 0;
            }
        """;
    [Theory] [MemberData(nameof(Cases))]
    public void Complete_row_calls_match_original_records_and_field_units(string name,string input,char delimiter,char quote,char escape,bool skip,int comment,int capacity)
    {
        var c=CsvRowTests.Compile(Kernel+Harness+"static int Main()=>"+Call([name,input,delimiter,quote,escape,skip,comment,capacity])+";}",reader:true);
        Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        var result=c.InterpretWithResources(stepLimit:30_000_000);
        Assert.Equal(0,result.ExitCode);Assert.Equal(result.AllocationCount,result.DropCount);
    }
    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Native_complete_row_calls_match_original_with_cleanup(bool optimize)
    {
        string calls=string.Join("",Cases().Select((item,i)=>"if("+Call(item)+"!=0)return "+(i+1)+";"));
        var c=CsvRowTests.Compile(Kernel+Harness+"static int Main(){"+calls+"return 0;}}",reader:true);
        Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        using var directory=new TestDirectory();var build=await NativeBuild.BuildAsync(c,Path.Combine(directory.Path,"row-scan.exe"),optimize);
        Assert.Equal(0,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }
}

using System.Runtime.InteropServices;
using System.Text;
using Xunit;

namespace Sharpest.Compiler.Tests;

// Copied into the isolated candidate's tests, never the default test project.
public sealed class StorePathCandidateTests
{
    [WindowsTheory]
    [InlineData("plain", true, true)]
    [InlineData("inverse", true, true)]
    [InlineData("captured", true, true)]
    [InlineData("varying", false, false)]
    [InlineData("load", false, false)]
    [InlineData("volatile-load", false, false)]
    [InlineData("call", false, false)]
    [InlineData("volatile-store", false, false)]
    [InlineData("atomic-store", false, false)]
    [InlineData("header-store", true, false)]
    [InlineData("escape", true, false)]
    [InlineData("reentry", true, false)]
    public void Selection_and_cloning_preserve_verified_SSA_and_excluded_effects(string kind, bool selected, bool cloned)
    {
        var (ir, changed) = Transform(Fixture(kind), selected);
        Assert.Equal(cloned, changed);
        Assert.Equal(kind=="call"?2:1, ir.Split("call i32 @work(").Length - 1);
        if (cloned)
        {
            Assert.Contains("store.path.condition = freeze i1", ir);
            Assert.Contains("store.path.header", ir);
            Assert.Contains("store.path.latch", ir);
        }
        else Assert.DoesNotContain("store.path.header", ir);
    }

    [WindowsTheory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task Original_and_cloned_libraries_match_every_output_effect_and_continuation_phi(bool inverse, bool optimize)
    {
        var original=Fixture(inverse ? "inverse" : "plain");
        var (candidate,changed)=Transform(original,true);
        Assert.True(changed);
        using var directory=new TestDirectory();
        foreach (var (name,ir) in new[] { ("parent",original), ("candidate",candidate) })
        {
            var stem=Path.Combine(directory.Path,name);
            await Build(ir,stem,optimize,true);
            var module=NativeLibrary.Load(stem+".dll");
            try
            {
                var run=Marshal.GetDelegateForFunctionPointer<Kernel>(NativeLibrary.GetExport(module,"run"));
                foreach (var length in new[] {0,1,7,257})
                foreach (var seed in new[] {int.MinValue,-17,0,1,int.MaxValue})
                foreach (var count in new[] {0,1,7,17,257})
                {
                    var values=Enumerable.Repeat(0x5A5A5A5A,count+8).ToArray();
                    var pin=GCHandle.Alloc(values,GCHandleType.Pinned);
                    try
                    {
                        Assert.Equal(count+(length==0?0:count*65536),run(length,seed,pin.AddrOfPinnedObject()+16,count));
                        for(var i=0;i<values.Length;i++)
                            Assert.Equal(i<4 || i>=count+4 ? 0x5A5A5A5A : length==0 ? 0 : unchecked(seed+(i-4)*17)^length,values[i]);
                    }
                    finally { pin.Free(); }
                }
                Assert.Equal(0,run(-1,0,0,0));
            }
            finally { NativeLibrary.Free(module); }
        }
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Zero_iterations_do_not_speculate_panic_and_nonzero_iterations_still_panic(bool optimize)
    {
        var (ir,changed)=Transform(Fixture("plain"),true);Assert.True(changed);
        using var directory=new TestDirectory();
        foreach(var count in new[]{0,1})
        {
            var stem=Path.Combine(directory.Path,"panic"+count);
            var driver=ir+"\ndefine void @mainCRTStartup() {\n %v=call i32 @run(i32 -1,i32 0,ptr null,i32 "+count+")\n call void @ExitProcess(i32 %v)\n unreachable\n}\n";
            await Build(driver,stem,optimize,false);
            var result=await ProcessRunner.RunAsync(stem+".exe",[]);
            Assert.Equal(count==0?0:70,result.ExitCode);
        }
    }

    private static async Task Build(string ir,string stem,bool optimize,bool library)
    {
        NativeLlvm.EmitObject(ir,stem+".obj",optimize);
        var tools=NativeToolchain.Discover();
        var options=new List<string>{"/nologo","/machine:x64","/nodefaultlib","/out:"+stem+(library?".dll":".exe"),stem+".obj",
            tools.Kernel32Path,tools.RuntimeLibraryPath!,Path.Combine(Path.GetDirectoryName(tools.RuntimeLibraryPath)!,"libvcruntime.lib")};
        options.AddRange(library?["/dll","/noentry","/export:run"]:["/subsystem:console","/entry:mainCRTStartup"]);
        var link=await ProcessRunner.RunAsync(tools.LinkerPath,options);
        Assert.True(link.ExitCode==0,link.StandardOutput+link.StandardError);
    }

    private static (string Ir,bool Changed) Transform(string input,bool selected)
    {
        var context=LLVMContextCreate();nint module=0;
        try
        {
            var bytes=Encoding.UTF8.GetBytes(input);
            var buffer=LLVMCreateMemoryBufferWithMemoryRangeCopy(bytes,(nuint)bytes.Length,"store-path-test");
            Assert.Equal(0,LLVMParseIRInContext(context,buffer,out module,out var error));Message(error);
            Verify();var function=LLVMGetNamedFunction(module,"run");
            Assert.Equal(selected,NativeLlvm.HasInvariantStoreCycle(function));
            var before=Message(LLVMPrintModuleToString(module));
            var changed=NativeLlvm.CloneInvariantStorePath(context,function);
            Verify();var after=Message(LLVMPrintModuleToString(module));
            if(!changed)Assert.Equal(before,after);
            Assert.False(NativeLlvm.CloneInvariantStorePath(context,function)); // no repeated versioning
            Verify();return(after,changed);
            void Verify()
            {
                var status=LLVMVerifyModule(module,2,out var message);Assert.True(status==0,Message(message));
            }
        }
        finally { if(module!=0)LLVMDisposeModule(module);LLVMContextDispose(context); }
    }

    private static string Fixture(string kind)
    {
        var condition=kind=="varying"?"%bit=and i32 %i,1\n %condition=icmp eq i32 %bit,0":
            kind is "load" or "volatile-load"?"%loaded=load "+(kind=="volatile-load"?"volatile ":"")+"i32,ptr %output\n %condition=icmp eq i32 %loaded,0":"";
        var entry=condition==""?kind=="captured"?"%condition=load volatile i1,ptr @flag":"%condition=icmp "+(kind=="inverse"?"ne":"eq")+" i32 %length,0":"";
        var branch=kind=="inverse"?"br i1 %condition,label %work.block,label %latch":"br i1 %condition,label %latch,label %work.block";
        var store=kind=="volatile-store"?"store volatile i32 %result,ptr %at,align 4":kind=="atomic-store"?"store atomic i32 %result,ptr %at monotonic,align 4":"store i32 %result,ptr %at,align 4";
        var fixture = """
            @effects=internal global i32 0
            @flag=internal global i1 true
            declare void @ExitProcess(i32) noreturn
            define internal i32 @work(i32 %i,i32 %seed,i32 %length) noinline {
              %old=load volatile i32,ptr @effects
              %new=add i32 %old,1
              store volatile i32 %new,ptr @effects
              %product=mul i32 %i,17
              %sum=add i32 %product,%seed
              %result=xor i32 %sum,%length
              ret i32 %result
            }
            define i32 @run(i32 %length,i32 %seed,ptr %output,i32 %count) {
            entry:
              store volatile i32 0,ptr @effects
              %none=icmp eq i32 %count,0
              br i1 %none,label %empty,label %check
            empty:
              ret i32 0
            check:
              %bad=icmp slt i32 %length,0
              br i1 %bad,label %panic,label %preheader
            panic:
              call void @ExitProcess(i32 70)
              unreachable
            preheader:
              ENTRY
              br label %header
            header:
              %i=phi i32 [0,%preheader],[%next,%latch]
              %at=getelementptr i32,ptr %output,i32 %i
              HEADER
              CONDITION
              BRANCH
            work.block:
              %value=call i32 @work(i32 %i,i32 %seed,i32 %length)
              br label %latch
            latch:
              %result=phi i32 [0,%header],[%value,%work.block]
              STORE
              %next=add i32 %i,1
              %end=icmp eq i32 %next,%count
              br i1 %end,label %exit,label %header
            exit:
              %written=phi i32 [%next,%latch]
              %effects=load volatile i32,ptr @effects
              %scaled=mul i32 %effects,65536
              %total=add i32 %written,%scaled
              ret i32 %total
            }
            """.Replace("ENTRY",entry).Replace("HEADER",kind=="call"?"%extra=call i32 @work(i32 %i,i32 %seed,i32 %length)":kind=="header-store"?"store i32 %seed,ptr %output":"")
            .Replace("CONDITION",condition).Replace("BRANCH",branch).Replace("STORE",store)
            .Replace("%total=add i32 %written,%scaled",kind=="escape"?"%total=add i32 %i,%scaled":"%total=add i32 %written,%scaled");
        return kind=="reentry" ? fixture.Replace("call i32 @work(i32 %i,i32 %seed,i32 %length)","call i32 @work(i32 0,i32 %seed,i32 %length)")
            .Replace("%effects=load volatile i32,ptr @effects","%again=icmp slt i32 %length,0\n br i1 %again,label %work.block,label %return\nreturn:\n %effects=load volatile i32,ptr @effects") : fixture;
    }

    private static string Message(nint value)
    {
        try{return value==0?"":Marshal.PtrToStringUTF8(value)!;}
        finally{if(value!=0)LLVMDisposeMessage(value);}
    }
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]private delegate int Kernel(int length,int seed,nint output,int count);
    [DllImport("libLLVM",CallingConvention=CallingConvention.Cdecl)]private static extern nint LLVMContextCreate();
    [DllImport("libLLVM",CallingConvention=CallingConvention.Cdecl)]private static extern void LLVMContextDispose(nint context);
    [DllImport("libLLVM",CallingConvention=CallingConvention.Cdecl)]private static extern nint LLVMCreateMemoryBufferWithMemoryRangeCopy(byte[] data,nuint size,[MarshalAs(UnmanagedType.LPUTF8Str)]string name);
    [DllImport("libLLVM",CallingConvention=CallingConvention.Cdecl)]private static extern int LLVMParseIRInContext(nint context,nint buffer,out nint module,out nint error);
    [DllImport("libLLVM",CallingConvention=CallingConvention.Cdecl)]private static extern int LLVMVerifyModule(nint module,int action,out nint error);
    [DllImport("libLLVM",CallingConvention=CallingConvention.Cdecl)]private static extern nint LLVMGetNamedFunction(nint module,[MarshalAs(UnmanagedType.LPUTF8Str)]string name);
    [DllImport("libLLVM",CallingConvention=CallingConvention.Cdecl)]private static extern nint LLVMPrintModuleToString(nint module);
    [DllImport("libLLVM",CallingConvention=CallingConvention.Cdecl)]private static extern void LLVMDisposeMessage(nint message);
    [DllImport("libLLVM",CallingConvention=CallingConvention.Cdecl)]private static extern void LLVMDisposeModule(nint module);
}

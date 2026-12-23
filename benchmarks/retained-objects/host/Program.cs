using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
if(args.Length!=5) throw new ArgumentException("<library|empty> <dll-dir> <depth> <rounds> <seed>");
int depth=int.Parse(args[2]), rounds=int.Parse(args[3]), seed=int.Parse(args[4]);
long baseline=Process.GetCurrentProcess().WorkingSet64;
int output=seed&65535;
if(args[0]!="empty") {
 var h=NativeLibrary.Load(Path.GetFullPath(Path.Combine(args[1],args[0]+".dll")));
 var name=args[0]=="sharpest"?"retained":"retained";
 var fn=Marshal.GetDelegateForFunctionPointer<Kernel>(NativeLibrary.GetExport(h,name));
 for(int i=0;i<4;i++) output=fn(depth,rounds,seed);
}
using var p=Process.GetCurrentProcess(); p.Refresh();
Console.WriteLine(JsonSerializer.Serialize(new { Kind=args[0],Depth=depth,Rounds=rounds,Seed=seed,Output=output,BaselineWorkingSet=baseline,WorkingSet=p.WorkingSet64,PeakWorkingSet=p.PeakWorkingSet64,PrivateBytes=p.PrivateMemorySize64 }));
[UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Kernel(int depth,int rounds,int seed);




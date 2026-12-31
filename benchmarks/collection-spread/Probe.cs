using System;
using System.Runtime.InteropServices;
public static class CollectionSpreadProbe {
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Copy(nint source,int length,nint output,int capacity);
    public static string Verify(string path) {
        var handle=NativeLibrary.Load(path);
        try {
            var copy=Marshal.GetDelegateForFunctionPointer<Copy>(NativeLibrary.GetExport(handle,"copy"));
            foreach(var length in new[]{0,1,17,129}) {
                var input=new int[length];
                for(int i=0;i<length;i++)input[i]=i*3-4;
                var output=new int[length+4];
                Array.Fill(output,-1234567);
                var source=Marshal.AllocHGlobal(Math.Max(4,length*4));
                var destination=Marshal.AllocHGlobal(output.Length*4);
                try {
                    Marshal.Copy(input,0,source,input.Length);
                    Marshal.Copy(output,0,destination,output.Length);
                    var count=copy(source,length,destination+4,length+2);
                    Marshal.Copy(destination,output,0,output.Length);
                    if(count!=length+2||output[0]!=-1234567||output[^1]!=-1234567||output[1]!=1||output[^2]!=9)throw new Exception("shape or guard mismatch");
                    for(int i=0;i<length;i++)if(output[i+2]!=input[i])throw new Exception("content mismatch");
                } finally {Marshal.FreeHGlobal(source);Marshal.FreeHGlobal(destination);}
            }
            return path+": 4 fixed inputs, full output and canaries passed";
        } finally {NativeLibrary.Free(handle);}
    }
}
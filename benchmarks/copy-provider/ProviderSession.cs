using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

sealed class ProviderSession : IDisposable
{
    private readonly nint sharpest, rust, slot, original;
    private readonly string sharpestText, rustText;
    private bool restored;
    public nint Module { get; }
    public nint CopyAddress { get; }
    public object Before { get; }
    public object Active { get; }
    public int SlotRVA { get; }

    public ProviderSession(string root, string implementation)
    {
        sharpest=NativeLibrary.Load(Path.Combine(root,"native/Sharpest.dll"));
        try
        {
            rust=NativeLibrary.Load(Path.Combine(root,"native/Rust.dll"));
            try
            {
                var controls=System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(root,"controls.json"))).RootElement;
                int call=controls.GetProperty("SharpestCopyCallRVA").GetInt32();
                if(Marshal.ReadByte(sharpest+call)!=0xE8) throw new Exception("Expected frozen Sharpest direct copy call.");
                nint staticCopy=sharpest+call+5+Marshal.ReadInt32(sharpest+call+1);
                if(staticCopy-sharpest!=controls.GetProperty("SharpestCopyRVA").GetInt32()) throw new Exception("Copy target changed.");
                slot=FindImport(rust,"VCRUNTIME140.dll","memcpy");SlotRVA=checked((int)(slot-rust));
                original=Marshal.ReadIntPtr(slot);Before=Describe(original);
                sharpestText=TextHash(sharpest);rustText=TextHash(rust);
                Module=implementation=="Sharpest" ? sharpest : rust;
                if(implementation=="RustStatic") WritePointer(slot,staticCopy);
                else if(implementation is not ("Sharpest" or "Rust")) throw new ArgumentException("Unknown implementation.");
                CopyAddress=implementation=="Sharpest" ? staticCopy : Marshal.ReadIntPtr(slot);
                Active=Describe(CopyAddress);
            }
            catch { if(original!=0 && slot!=0) WritePointer(slot,original);NativeLibrary.Free(rust);throw; }
        }
        catch { NativeLibrary.Free(sharpest);throw; }
    }

    public object Finish()
    {
        object final=Describe(CopyAddress);
        string sharpestAfter=TextHash(sharpest),rustAfter=TextHash(rust);
        if(sharpestAfter!=sharpestText || rustAfter!=rustText) throw new Exception("Target machine code changed.");
        nint active=Marshal.ReadIntPtr(slot);
        if(Module==rust && active!=CopyAddress) throw new Exception("Intervention did not remain active.");
        WritePointer(slot,original);restored=true;
        if(Marshal.ReadIntPtr(slot)!=original) throw new Exception("IAT restoration failed.");
        return new {Before,Active,Final=final,Restored=Describe(Marshal.ReadIntPtr(slot)),SlotRVA,
            SlotAddress=slot.ToInt64(),RustModuleAddress=rust.ToInt64(),SharpestModuleAddress=sharpest.ToInt64(),
            OriginalIATAddress=original.ToInt64(),ActiveIATAddress=active.ToInt64(),RestoredIATAddress=Marshal.ReadIntPtr(slot).ToInt64(),
            SharpestTextSHA256=sharpestText,RustTextSHA256=rustText,SharpestTextAfterSHA256=sharpestAfter,RustTextAfterSHA256=rustAfter,
            TextUnchanged=true,RestorationVerified=true};
    }

    public static object Describe(nint pointer)
    {
        if(!GetModuleHandleExW(6,pointer,out nint module)) throw new Exception("Cannot resolve actual function address.");
        var path=new StringBuilder(32768);
        if(GetModuleFileNameW(module,path,path.Capacity)==0) throw new Exception("Cannot read loaded provider path.");
        byte[] disk=File.ReadAllBytes(path.ToString());int rva=checked((int)(pointer-module));
        int header=BitConverter.ToInt32(disk,0x3C);int table=header+24+BitConverter.ToUInt16(disk,header+20);
        int offset=-1;
        for(int i=0;i<BitConverter.ToUInt16(disk,header+6);i++)
        {
            int at=table+i*40,baseRva=BitConverter.ToInt32(disk,at+12),size=BitConverter.ToInt32(disk,at+16);
            if(rva>=baseRva && rva+64<=baseRva+size) offset=BitConverter.ToInt32(disk,at+20)+rva-baseRva;
        }
        if(offset<0) throw new Exception("Provider entry is outside file-backed code.");
        byte[] entry=new byte[64];Marshal.Copy(pointer,entry,0,entry.Length);
        byte[] fileEntry=disk.AsSpan(offset,64).ToArray();
        bool entryMatchesFile=entry.AsSpan().SequenceEqual(fileEntry);
        var version=FileVersionInfo.GetVersionInfo(path.ToString());
        return new {ResolvedPath=path.ToString(),Address=pointer.ToInt64(),ModuleAddress=module.ToInt64(),SHA256=Convert.ToHexString(SHA256.HashData(disk)),Bytes=disk.LongLength,
            EntryRVA=rva,EntryBytesBase64=Convert.ToBase64String(entry),FileEntryBytesBase64=Convert.ToBase64String(fileEntry),
            LoadedEntrySHA256=Convert.ToHexString(SHA256.HashData(entry)),FileEntrySHA256=Convert.ToHexString(SHA256.HashData(fileEntry)),
            EntryMatchesFile=entryMatchesFile,FileVersion=version.FileVersion,ProductVersion=version.ProductVersion};
    }

    private static nint FindImport(nint module,string library,string symbol)
    {
        int header=Marshal.ReadInt32(module+0x3C)+24;
        if(Marshal.ReadInt16(module+header)!=0x20B) throw new Exception("Expected PE32+.");
        int directory=Marshal.ReadInt32(module+header+120);
        for(int at=directory;Marshal.ReadInt32(module+at+12)!=0;at+=20)
        {
            string name=Marshal.PtrToStringAnsi(module+Marshal.ReadInt32(module+at+12))!;
            if(!name.Equals(library,StringComparison.OrdinalIgnoreCase)) continue;
            int lookup=Marshal.ReadInt32(module+at),table=Marshal.ReadInt32(module+at+16);
            for(int i=0;;i++)
            {
                long value=Marshal.ReadInt64(module+lookup+8*i);if(value==0) break;if(value<0) continue;
                if(Marshal.PtrToStringAnsi(module+checked((int)value)+2)==symbol) return module+table+8*i;
            }
        }
        throw new Exception("Frozen Rust memcpy import not found.");
    }

    private static string TextHash(nint module)
    {
        int pe=Marshal.ReadInt32(module+0x3C),table=pe+24+(ushort)Marshal.ReadInt16(module+pe+20);
        for(int i=0;i<(ushort)Marshal.ReadInt16(module+pe+6);i++)
        {
            int at=table+40*i;
            if(Marshal.PtrToStringAnsi(module+at)==".text")
            {
                byte[] bytes=new byte[Marshal.ReadInt32(module+at+8)];
                Marshal.Copy(module+Marshal.ReadInt32(module+at+12),bytes,0,bytes.Length);
                return Convert.ToHexString(SHA256.HashData(bytes));
            }
        }
        throw new Exception("Text section missing.");
    }

    private static void WritePointer(nint address,nint pointer)
    {
        if(!VirtualProtect(address,8,4,out uint previous)) throw new Exception("Cannot make import slot writable.");
        Marshal.WriteIntPtr(address,pointer);
        if(!VirtualProtect(address,8,previous,out _)) throw new Exception("Cannot restore import page protection.");
    }

    public void Dispose()
    {
        if(!restored) WritePointer(slot,original);
        NativeLibrary.Free(rust);NativeLibrary.Free(sharpest);
    }

    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] [return:MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetModuleHandleExW(uint flags,nint address,out nint module);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] private static extern int GetModuleFileNameW(nint module,StringBuilder path,int size);
    [DllImport("kernel32.dll")] [return:MarshalAs(UnmanagedType.Bool)]
    private static extern bool VirtualProtect(nint address,nuint bytes,uint protection,out uint previous);
}

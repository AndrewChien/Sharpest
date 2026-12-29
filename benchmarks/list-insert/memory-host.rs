use std::{env,fs,io::{Read,Write},mem,ptr};

type Kernel=unsafe extern "C" fn(i32,i32,i32)->i32;
#[link(name="kernel32")]
unsafe extern "system" {
    fn LoadLibraryW(path:*const u16)->isize;
    fn FreeLibrary(module:isize)->i32;
    fn GetProcAddress(module:isize,name:*const u8)->*mut ();
    fn GetModuleHandleW(name:*const u16)->isize;
    fn GetModuleFileNameW(module:isize,path:*mut u16,count:u32)->u32;
    fn GetCurrentProcess()->isize;
    fn GetCurrentProcessId()->u32;
    fn GetCurrentThreadId()->u32;
    fn GetProcessTimes(process:isize,creation:*mut u64,exit:*mut u64,kernel:*mut u64,user:*mut u64)->i32;
    fn QueryPerformanceCounter(value:*mut i64)->i32;
    fn K32GetProcessMemoryInfo(process:isize,counters:*mut Counters,size:u32)->i32;
}
#[repr(C)]
struct Counters {
    cb:u32,faults:u32,peak_working:usize,working:usize,peak_paged:usize,paged:usize,
    peak_nonpaged:usize,nonpaged:usize,pagefile:usize,peak_pagefile:usize,private:usize,
}
#[derive(Clone,Copy,Default)]
struct Snapshot {qpc:[i64;2],faults:u32,working:usize,peak_working:usize,private:usize,peak_commit:usize}
fn clock()->i64 {let mut q=0;assert_ne!(unsafe{QueryPerformanceCounter(&mut q)},0);q}
fn snapshot()->Snapshot {
    let start=clock();let size=mem::size_of::<Counters>() as u32;
    let mut c:Counters=unsafe{mem::zeroed()};c.cb=size;
    assert_ne!(unsafe{K32GetProcessMemoryInfo(GetCurrentProcess(),&mut c,size)},0);
    Snapshot{qpc:[start,clock()],faults:c.faults,working:c.working,peak_working:c.peak_working,private:c.private,peak_commit:c.peak_pagefile}
}
fn js(text:&str)->String {
    let mut out=String::from("\"");
    for c in text.chars(){match c{'"'=>out.push_str("\\\""),'\\'=>out.push_str("\\\\"),
        c if c<' '=>out.push_str(&format!("\\u{:04x}",c as u32)),c=>out.push(c)}}out.push('"');out
}
fn clr()->[isize;3]{["coreclr.dll","clr.dll","mscoree.dll"].map(|s|{
    let wide:Vec<_>=s.encode_utf16().chain(Some(0)).collect();unsafe{GetModuleHandleW(wide.as_ptr())}
})}
fn path_into(module:isize,buffer:&mut [u16])->usize {
    let n=unsafe{GetModuleFileNameW(module,buffer.as_mut_ptr(),buffer.len() as u32)} as usize;
    assert!(n>0&&n<buffer.len());n
}
#[derive(Debug,PartialEq,Eq)]
struct Input {export:i32,width:i32,index:i32,seed:i32,calls:i32,expected:i32}
fn int(r:&mut impl Read)->i32 {let mut b=[0;4];r.read_exact(&mut b).unwrap();i32::from_le_bytes(b)}
fn input(bytes:&[u8])->Input {
    let mut r=bytes;assert_eq!(int(&mut r),1);
    let c=Input{export:int(&mut r),width:int(&mut r),index:int(&mut r),seed:int(&mut r),calls:int(&mut r),expected:int(&mut r)};
    assert!((0..4).contains(&c.export)&&(32..=262144).contains(&c.calls)&&c.calls%32==0&&r.is_empty());c
}
#[inline(never)]
unsafe fn batch(kernel:Kernel,c:&Input,values:&mut [i32]){
    for value in values{*value=unsafe{kernel(c.width,c.index,c.seed)};assert_eq!(*value,c.expected);}
}
fn main(){
    assert!(cfg!(target_os="windows")&&cfg!(target_arch="x86_64")&&cfg!(target_endian="little"));
    let args:Vec<_>=env::args().collect();assert_eq!(args.len(),7);
    let case:usize=args[3].parse().unwrap();let index:usize=args[4].parse().unwrap();assert!(case<32&&index<7);
    let role=&args[5];assert!(["control","sharpest","rust"].contains(&role.as_str()));assert_eq!(args[1]=="-",role=="control");
    assert_eq!(clr(),[0;3]);let mut snapshots=[Snapshot::default();6];
    let mut path=[0u16;2048];let start=clock();snapshots[0]=snapshot();
    let bytes=fs::read(&args[2]).unwrap();let c=input(&bytes);let mut values=[!c.expected;40];snapshots[1]=snapshot();
    let wide:Vec<_>=args[1].encode_utf16().chain(Some(0)).collect();
    let module=if role=="control"{0}else{let m=unsafe{LoadLibraryW(wide.as_ptr())};assert_ne!(m,0);m};
    let names=[c"scalar",c"scalar_grow",c"owned",c"owned_grow"];
    let address=if module==0{ptr::null_mut()}else{unsafe{GetProcAddress(module,names[c.export as usize].as_ptr().cast())}};
    assert!(module==0||!address.is_null());let path_len=if module==0{0}else{path_into(module,&mut path)};
    let kernel=if module==0{None}else{Some(unsafe{mem::transmute::<*mut (),Kernel>(address)})};snapshots[2]=snapshot();
    if let Some(f)=kernel{unsafe{batch(f,&c,&mut values[..8])}}snapshots[3]=snapshot();
    if let Some(f)=kernel{unsafe{batch(f,&c,&mut values[8..])}}
    assert_eq!(input(&bytes),c);std::hint::black_box((&bytes,&c,&values));snapshots[4]=snapshot();
    if module!=0{assert_ne!(unsafe{FreeLibrary(module)},0);assert_eq!(unsafe{GetModuleHandleW(wide.as_ptr())},0);}
    snapshots[5]=snapshot();let end=clock();assert_eq!(clr(),[0;3]);
    // Formatting, path allocation and report I/O follow the final snapshot.
    let binary=if module==0{"-".into()}else{String::from_utf16(&path[..path_len]).unwrap()};
    let host=unsafe{GetModuleHandleW(ptr::null())};let n=path_into(host,&mut path);let host_path=String::from_utf16(&path[..n]).unwrap();
    let (mut creation,mut exit,mut kernel_time,mut user_time)=(0,0,0,0);
    assert_ne!(unsafe{GetProcessTimes(GetCurrentProcess(),&mut creation,&mut exit,&mut kernel_time,&mut user_time)},0);
    let stages=["BeforeRead","AfterRead","AfterLoad","AfterWarmup","AfterWork","AfterUnload"];
    let records=snapshots.iter().zip(stages).map(|(s,stage)|format!(
        "{{\"Stage\":{},\"Qpc\":{:?},\"PageFaultCount\":{},\"WorkingSet\":{},\"PeakWorkingSet\":{},\"PrivateUsage\":{},\"PeakCommit\":{}}}",
        js(stage),s.qpc,s.faults,s.working,s.peak_working,s.private,s.peak_commit)).collect::<Vec<_>>().join(",");
    let record=format!(concat!("{{\"Revision\":1,\"Carrier\":\"Native\",\"Case\":{},\"ProcessIndex\":{},\"Role\":{},\"PID\":{},\"TID\":{},",
        "\"ProcessCreationFileTime\":{},\"Host\":{},\"HostBase\":{},\"LoopEntry\":{},\"Binary\":{},\"ModuleBase\":{},\"Export\":{},",
        "\"InputPath\":{},\"InputBytes\":{},\"InputFileCapacityBytes\":{},\"ScalarParameterBytes\":{},\"OriginalTimingCalls\":{},\"InputUnchanged\":true,\"Unloaded\":true,",
        "\"StartQpc\":{},\"EndQpc\":{},\"ClrModuleHandles\":{:?},\"MemoryApi\":\"K32GetProcessMemoryInfo/PROCESS_MEMORY_COUNTERS_EX\",",
        "\"Values\":{:?},\"Snapshots\":[{}]}}"),
        case,index,js(role),unsafe{GetCurrentProcessId()},unsafe{GetCurrentThreadId()},creation,js(&host_path),host,batch as *const () as usize,
        js(&binary),module,address as usize,js(&args[2]),bytes.len(),bytes.capacity(),mem::size_of::<Input>(),c.calls,start,end,clr(),values,records);
    let mut f=fs::OpenOptions::new().create_new(true).write(true).open(&args[6]).unwrap();f.write_all(record.as_bytes()).unwrap();
}

#[cfg(test)]
mod tests {
    use super::*;
    fn bytes()->Vec<u8>{[1i32,2,16,4,7,32,123].into_iter().flat_map(i32::to_le_bytes).collect()}
    #[test] fn exact_single_task_parser(){let data=bytes();let c=input(&data);assert_eq!(c,Input{export:2,width:16,index:4,seed:7,calls:32,expected:123});assert_eq!(mem::size_of::<Input>(),24);}
    #[test] #[should_panic] fn trailing_input_is_rejected(){let mut data=bytes();data.push(0);input(&data);}
    #[test] #[should_panic] fn invalid_export_is_rejected(){let mut data=bytes();data[4..8].copy_from_slice(&4i32.to_le_bytes());input(&data);}
    #[test] #[should_panic] fn invalid_calls_is_rejected(){let mut data=bytes();data[20..24].copy_from_slice(&31i32.to_le_bytes());input(&data);}
    #[test] #[should_panic] fn changed_source_is_rejected(){let data=bytes();let mut c=input(&data);c.width=17;assert_eq!(input(&data),c);}
    #[test] #[should_panic] fn wrong_complete_return_is_rejected(){unsafe extern "C" fn wrong(_:i32,_:i32,_:i32)->i32{2}unsafe{batch(wrong,&input(&bytes()),&mut [0;40])}}
    #[test] fn actual_private_commit_observes_touched_native_pages(){
        #[link(name="kernel32")] unsafe extern "system" {
            fn VirtualAlloc(address:*mut u8,size:usize,kind:u32,protection:u32)->*mut u8;
            fn VirtualFree(address:*mut u8,size:usize,kind:u32)->i32;
        }
        assert_eq!(mem::size_of::<Counters>(),80);assert_eq!(mem::offset_of!(Counters,working),16);assert_eq!(mem::offset_of!(Counters,private),72);
        let before=snapshot();let size=16*1024*1024;let block=unsafe{VirtualAlloc(ptr::null_mut(),size,0x3000,4)};assert!(!block.is_null());
        for at in (0..size).step_by(4096){unsafe{ptr::write_volatile(block.add(at),65)}}
        let live=snapshot();assert_ne!(unsafe{VirtualFree(block,0,0x8000)},0);let released=snapshot();
        assert!(live.private>=before.private+size&&released.private+size<=live.private&&live.working>=before.working);
        assert!(before.qpc[1]<=live.qpc[0]&&live.qpc[1]<=released.qpc[0]);
        println!("private before/live/released: {}/{}/{}",before.private,live.private,released.private);
    }
}

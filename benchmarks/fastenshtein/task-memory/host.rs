use std::{env,fs,io::{Read,Write},mem,ptr};

type Kernel=unsafe extern "C" fn(*const u16,i32,*const u16,i32)->i32;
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
struct Input {first:Vec<u16>,second:Vec<u16>,calls:i32,expected:i32}
fn int(r:&mut impl Read)->i32 {let mut b=[0;4];r.read_exact(&mut b).unwrap();i32::from_le_bytes(b)}
fn units(r:&mut impl Read)->Vec<u16>{
    let n=usize::try_from(int(r)).unwrap();assert!(n<=16777216);
    (0..n).map(|_|{let mut b=[0;2];r.read_exact(&mut b).unwrap();u16::from_le_bytes(b)}).collect()
}
fn input(bytes:&[u8])->Input {
    let mut r=bytes;assert_eq!(int(&mut r),1);
    let first=units(&mut r);let second=units(&mut r);let calls=int(&mut r);let expected=int(&mut r);
    assert!(calls>=48&&calls%48==0&&r.is_empty());Input{first,second,calls,expected}
}
fn unchanged(bytes:&[u8],c:&Input){
    let mut r=bytes;assert_eq!(int(&mut r),1);
    for values in [&c.first,&c.second]{
        assert_eq!(usize::try_from(int(&mut r)).unwrap(),values.len());
        for &value in values{let mut b=[0;2];r.read_exact(&mut b).unwrap();assert_eq!(u16::from_le_bytes(b),value);}
    }
    assert_eq!(int(&mut r),c.calls);assert_eq!(int(&mut r),c.expected);assert!(r.is_empty());
}
#[inline(never)]
unsafe fn batch(kernel:Kernel,c:&Input,values:&mut [i32]){
    let a=if c.first.is_empty(){ptr::null()}else{c.first.as_ptr()};
    let b=if c.second.is_empty(){ptr::null()}else{c.second.as_ptr()};
    for value in values{*value=unsafe{kernel(a,c.first.len() as i32,b,c.second.len() as i32)};assert_eq!(*value,c.expected);}
}
fn main(){
    assert!(cfg!(target_os="windows")&&cfg!(target_arch="x86_64")&&cfg!(target_endian="little"));
    let args:Vec<_>=env::args().collect();assert_eq!(args.len(),7);
    let case:usize=args[3].parse().unwrap();let index:usize=args[4].parse().unwrap();assert!(case<46&&index<7);
    let role=&args[5];assert!(["control","sharpest","rust"].contains(&role.as_str()));assert_eq!(args[1]=="-",role=="control");
    assert_eq!(clr(),[0;3]);let mut snapshots=[Snapshot::default();6];
    let mut path=[0u16;2048];let start=clock();snapshots[0]=snapshot();
    let bytes=fs::read(&args[2]).unwrap();let c=input(&bytes);let mut values=[!c.expected;40];snapshots[1]=snapshot();
    let wide:Vec<_>=args[1].encode_utf16().chain(Some(0)).collect();
    let module=if role=="control"{0}else{let m=unsafe{LoadLibraryW(wide.as_ptr())};assert_ne!(m,0);m};
    let address=if module==0{ptr::null_mut()}else{unsafe{GetProcAddress(module,c"distance".as_ptr().cast())}};
    assert!(module==0||!address.is_null());let path_len=if module==0{0}else{path_into(module,&mut path)};
    let kernel=if module==0{None}else{Some(unsafe{mem::transmute::<*mut (),Kernel>(address)})};snapshots[2]=snapshot();
    if let Some(f)=kernel{unsafe{batch(f,&c,&mut values[..8])}}snapshots[3]=snapshot();
    if let Some(f)=kernel{unsafe{batch(f,&c,&mut values[8..])}}
    unchanged(&bytes,&c);std::hint::black_box((&bytes,&c,&values));snapshots[4]=snapshot();
    if module!=0{assert_ne!(unsafe{FreeLibrary(module)},0);assert_eq!(unsafe{GetModuleHandleW(wide.as_ptr())},0);}
    snapshots[5]=snapshot();let end=clock();assert_eq!(clr(),[0;3]);
    // All formatting, path allocation and report I/O occur after the final snapshot.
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
        "\"InputPath\":{},\"InputBytes\":{},\"InputFileCapacityBytes\":{},\"InputCapacityBytes\":{},\"OriginalTimingCalls\":{},\"InputUnchanged\":true,\"Unloaded\":true,",
        "\"StartQpc\":{},\"EndQpc\":{},\"ClrModuleHandles\":{:?},\"MemoryApi\":\"K32GetProcessMemoryInfo/PROCESS_MEMORY_COUNTERS_EX\",",
        "\"Values\":{:?},\"Snapshots\":[{}]}}"),
        case,index,js(role),unsafe{GetCurrentProcessId()},unsafe{GetCurrentThreadId()},creation,js(&host_path),host,batch as *const () as usize,
        js(&binary),module,address as usize,js(&args[2]),bytes.len(),bytes.capacity(),2*(c.first.capacity()+c.second.capacity()),c.calls,start,end,clr(),values,records);
    let mut f=fs::OpenOptions::new().create_new(true).write(true).open(&args[6]).unwrap();f.write_all(record.as_bytes()).unwrap();
}

#[cfg(test)]
mod tests {
    use super::*;
    fn bytes()->Vec<u8>{[1i32.to_le_bytes().as_slice(),1i32.to_le_bytes().as_slice(),&7u16.to_le_bytes(),
        0i32.to_le_bytes().as_slice(),48i32.to_le_bytes().as_slice(),1i32.to_le_bytes().as_slice()].concat()}
    #[test] fn exact_single_task_parser(){let data=bytes();let c=input(&data);assert_eq!(c,Input{first:vec![7],second:vec![],calls:48,expected:1});unchanged(&data,&c);}
    #[test] #[should_panic] fn trailing_input_is_rejected(){let mut data=bytes();data.push(0);input(&data);}
    #[test] #[should_panic] fn negative_length_is_rejected(){units(&mut (-1i32).to_le_bytes().as_slice());}
    #[test] #[should_panic] fn mutated_source_is_rejected(){let data=bytes();let mut c=input(&data);c.first[0]=8;unchanged(&data,&c);}
    #[test] #[should_panic] fn wrong_complete_return_is_rejected(){unsafe extern "C" fn wrong(_: *const u16,_:i32,_:*const u16,_:i32)->i32{2}unsafe{batch(wrong,&input(&bytes()),&mut [0;40])}}
    #[test] fn actual_private_commit_observes_touched_native_pages(){
        #[link(name="kernel32")] unsafe extern "system" {
            fn VirtualAlloc(address:*mut u8,size:usize,kind:u32,protection:u32)->*mut u8;
            fn VirtualFree(address:*mut u8,size:usize,kind:u32)->i32;
        }
        assert_eq!(mem::size_of::<Counters>(),80);assert_eq!(mem::offset_of!(Counters,working),16);assert_eq!(mem::offset_of!(Counters,private),72);
        let before=snapshot();let size=16*1024*1024;let block=unsafe{VirtualAlloc(ptr::null_mut(),size,0x3000,4)};assert!(!block.is_null());
        for at in (0..size).step_by(4096){unsafe{ptr::write_volatile(block.add(at),65)}}
        let live=snapshot();assert_ne!(unsafe{VirtualFree(block,0,0x8000)},0);let released=snapshot();
        assert!(live.private>=before.private+size&&released.private+size<=live.private);assert!(live.working>=before.working);
        assert!(before.qpc[1]<=live.qpc[0]&&live.qpc[1]<=released.qpc[0]);
        println!("private before/live/released: {}/{}/{}",before.private,live.private,released.private);
    }
}

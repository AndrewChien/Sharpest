use std::{env,fs,io::Read,mem,ptr};

type Kernel=unsafe extern "C" fn(*const u16,i32,*const u16,i32,i32,i32)->i32;
#[link(name="kernel32")]
unsafe extern "system" {
    fn LoadLibraryW(path:*const u16)->isize;
    fn FreeLibrary(module:isize)->i32;
    fn GetProcAddress(module:isize,name:*const u8)->*mut ();
    fn GetModuleHandleW(name:*const u16)->isize;
    fn GetModuleFileNameW(module:isize,path:*mut u16,count:u32)->u32;
    fn GetCurrentProcess()->isize;
    fn GetCurrentProcessId()->u32;
    fn GetProcessTimes(process:isize,creation:*mut u64,exit:*mut u64,kernel:*mut u64,user:*mut u64)->i32;
    fn QueryPerformanceCounter(value:*mut i64)->i32;
    fn K32GetProcessMemoryInfo(process:isize,counters:*mut MemoryCounters,bytes:u32)->i32;
}
#[repr(C)]
struct MemoryCounters {
    bytes:u32,faults:u32,peak_working:usize,working:usize,peak_paged:usize,paged:usize,
    peak_nonpaged:usize,nonpaged:usize,pagefile:usize,peak_pagefile:usize,private:usize,
}
#[derive(Clone,Copy,Default)]
struct Snapshot {qpc:i64,working:usize,peak_working:usize,private:usize,peak_private:usize}
fn clock()->i64 {let mut qpc=0;assert_ne!(unsafe{QueryPerformanceCounter(&mut qpc)},0);qpc}
fn snapshot()->Snapshot {
    let bytes=mem::size_of::<MemoryCounters>() as u32;
    let mut c:MemoryCounters=unsafe{mem::zeroed()};c.bytes=bytes;
    assert_ne!(unsafe{K32GetProcessMemoryInfo(GetCurrentProcess(),&mut c,bytes)},0);
    Snapshot{qpc:clock(),working:c.working,peak_working:c.peak_working,private:c.private,peak_private:c.peak_pagefile}
}
fn js(text:&str)->String {
    let mut out=String::from("\"");
    for c in text.chars(){match c {'"'=>out.push_str("\\\""),'\\'=>out.push_str("\\\\"),
        c if c<' '=>out.push_str(&format!("\\u{:04x}",c as u32)),c=>out.push(c)}}
    out.push('"');out
}
struct Input {first:Vec<u16>,second:Vec<u16>,expected:i32,rounds:i32}
fn read_i32(reader:&mut impl Read)->i32 {
    let mut b=[0;4];reader.read_exact(&mut b).unwrap();i32::from_le_bytes(b)
}
fn read_unit(reader:&mut impl Read)->u16 {
    let mut b=[0;2];reader.read_exact(&mut b).unwrap();u16::from_le_bytes(b)
}
fn read_units(reader:&mut impl Read)->Vec<u16> {
    let n=usize::try_from(read_i32(reader)).unwrap();(0..n).map(|_|read_unit(reader)).collect()
}
fn read_inputs(bytes:&[u8])->Vec<Input> {
    let mut reader=bytes;assert_eq!(read_i32(&mut reader),40);
    let result=(0..40).map(|_|{
        let first=read_units(&mut reader);let second=read_units(&mut reader);
        assert!(read_i32(&mut reader)>0);let expected=read_i32(&mut reader);let rounds=read_i32(&mut reader);
        assert!(rounds==1||rounds==16);Input{first,second,expected,rounds}
    }).collect();assert!(reader.is_empty());result
}
fn check_unchanged(bytes:&[u8],inputs:&[Input]) {
    let mut reader=bytes;assert_eq!(read_i32(&mut reader),40);
    for input in inputs {
        for units in [&input.first,&input.second] {
            assert_eq!(usize::try_from(read_i32(&mut reader)).unwrap(),units.len());
            for &unit in units {assert_eq!(read_unit(&mut reader),unit);}
        }
        assert!(read_i32(&mut reader)>0);assert_eq!(read_i32(&mut reader),input.expected);assert_eq!(read_i32(&mut reader),input.rounds);
    }
    assert!(reader.is_empty());
}
#[inline(never)]
unsafe fn batch(kernel:Kernel,inputs:&[Input],outputs:&mut [i32]) {
    for (input,value) in inputs.iter().zip(outputs.iter_mut()) {
        *value=unsafe{kernel(if input.first.is_empty(){ptr::null()}else{input.first.as_ptr()},input.first.len() as i32,
            if input.second.is_empty(){ptr::null()}else{input.second.as_ptr()},input.second.len() as i32,input.expected,input.rounds)};
        assert_eq!(*value,0);
    }
}
fn clr_handles()->[isize;3] {
    ["coreclr.dll","clr.dll","mscoree.dll"].map(|s|{
        let n:Vec<_>=s.encode_utf16().chain(Some(0)).collect();unsafe{GetModuleHandleW(n.as_ptr())}
    })
}
fn main() {
    assert!(cfg!(target_os="windows")&&cfg!(target_arch="x86_64")&&cfg!(target_endian="little"));
    let args:Vec<_>=env::args().collect();assert_eq!(args.len(),5);
    let index:u32=args[3].parse().unwrap();let mut snapshots=[Snapshot::default();7];
    let mut warmup=[i32::MIN;40];let mut values=[i32::MIN;200];
    let start=clock();assert_eq!(clr_handles(),[0;3]);snapshots[0]=snapshot();
    let bytes=fs::read(&args[2]).unwrap();let inputs=read_inputs(&bytes);snapshots[1]=snapshot();
    let module=if args[1]=="-"{0}else{
        let path:Vec<_>=args[1].encode_utf16().chain(Some(0)).collect();
        let m=unsafe{LoadLibraryW(path.as_ptr())};assert_ne!(m,0);m
    };
    let address=if module==0{ptr::null_mut()}else{unsafe{GetProcAddress(module,c"check".as_ptr().cast())}};
    assert!(module==0||!address.is_null());
    let mut module_path=[0u16;1024];
    let binary_path=if module==0{"-".into()}else{
        let size=unsafe{GetModuleFileNameW(module,module_path.as_mut_ptr(),module_path.len() as u32)};
        assert!(size>0&&(size as usize)<module_path.len());String::from_utf16(&module_path[..size as usize]).unwrap()
    };
    snapshots[2]=snapshot();
    let kernel=if module==0{None}else{Some(unsafe{mem::transmute::<*mut (),Kernel>(address)})};
    let calibration=kernel.map(|f|unsafe{f(ptr::null(),0,ptr::null(),0,1,1)});
    assert!(module==0||calibration==Some(2));snapshots[3]=snapshot();
    if let Some(f)=kernel {unsafe{batch(f,&inputs,&mut warmup)}}
    snapshots[4]=snapshot();
    if let Some(f)=kernel {for row in values.chunks_mut(40) {unsafe{batch(f,&inputs,row)}}}
    check_unchanged(&bytes,&inputs);std::hint::black_box((&bytes,&inputs,&warmup,&values));snapshots[5]=snapshot();
    if module!=0{assert_ne!(unsafe{FreeLibrary(module)},0);}
    snapshots[6]=snapshot();let end=clock();assert_eq!(clr_handles(),[0;3]);
    // Resolve the host after the final snapshot; remaining report construction is outside the observation stages.
    let host=unsafe{GetModuleHandleW(ptr::null())};
    let size=unsafe{GetModuleFileNameW(host,module_path.as_mut_ptr(),module_path.len() as u32)};
    assert!(size>0&&(size as usize)<module_path.len());
    let host_path=String::from_utf16(&module_path[..size as usize]).unwrap();
    let mut creation=0;let mut exit=0;let mut kernel_time=0;let mut user_time=0;
    assert_ne!(unsafe{GetProcessTimes(GetCurrentProcess(),&mut creation,&mut exit,&mut kernel_time,&mut user_time)},0);
    let stages=["BeforeRead","AfterRead","AfterLoad","AfterCalibration","AfterWarmup","AfterWork","AfterUnload"];
    let records=snapshots.iter().zip(stages).map(|(s,stage)|format!(
        "{{\"Stage\":{},\"Qpc\":{},\"WorkingSet\":{},\"PeakWorkingSet\":{},\"PrivateBytes\":{},\"PeakPrivateCommit\":{}}}",
        js(stage),s.qpc,s.working,s.peak_working,s.private,s.peak_private)).collect::<Vec<_>>().join(",");
    let output=if module==0{"null".into()}else{format!("{:?}",values)};
    let warmup_output=if module==0{"null".into()}else{format!("{:?}",warmup)};
    let control=calibration.map_or("null".into(),|v|v.to_string());
    let record=format!(concat!("{{\"Carrier\":\"Native\",\"ProcessIndex\":{},\"PID\":{},\"ProcessCreationFileTime\":{},",
        "\"Host\":{},\"HostBase\":{},\"LoopEntry\":{},\"Binary\":{},\"ModuleBase\":{},\"Export\":{},",
        "\"InputPath\":{},\"InputBytes\":{},\"InputUnchanged\":true,\"StartQpc\":{},\"EndQpc\":{},",
        "\"MemoryApi\":\"K32GetProcessMemoryInfo/PROCESS_MEMORY_COUNTERS_EX\",\"ClrModuleHandles\":{:?},",
        "\"Calibration\":{},\"WarmupValues\":{},\"Values\":{},\"Snapshots\":[{}]}}"),
        index,unsafe{GetCurrentProcessId()},creation,js(&host_path),host,batch as *const () as usize,js(&binary_path),module,address as usize,
        js(&args[2]),bytes.len(),start,end,clr_handles(),control,warmup_output,output,records);
    let mut file=fs::OpenOptions::new().create_new(true).write(true).open(&args[4]).unwrap();
    std::io::Write::write_all(&mut file,record.as_bytes()).unwrap();
}

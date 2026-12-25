use std::{env,fs,io::{Read,Write},mem,ptr};
type Kernel=unsafe extern "C" fn(*const u16,i32,i32,i32,i32,i32,i32,i32,i32,i32,i32)->i32;
#[link(name="kernel32")]
unsafe extern "system" {
    fn LoadLibraryW(path:*const u16)->isize;
    fn FreeLibrary(module:isize)->i32;
    fn GetProcAddress(module:isize,name:*const u8)->*mut ();
    fn GetModuleHandleW(name:*const u16)->isize;
    fn GetModuleFileNameW(module:isize,path:*mut u16,count:u32)->u32;
    fn QueryPerformanceCounter(value:*mut i64)->i32;
    fn QueryPerformanceFrequency(value:*mut i64)->i32;
    fn GetCurrentProcessId()->u32;
    fn GetCurrentThreadId()->u32;
    fn GetCurrentProcessorNumber()->u32;
    fn GetCurrentProcess()->isize;
    fn GetCurrentThread()->isize;
    fn GetProcessTimes(process:isize,creation:*mut u64,exit:*mut u64,kernel:*mut u64,user:*mut u64)->i32;
    fn GetThreadTimes(thread:isize,creation:*mut u64,exit:*mut u64,kernel:*mut u64,user:*mut u64)->i32;
    fn K32GetProcessMemoryInfo(process:isize,counters:*mut MemoryCounters,bytes:u32)->i32;
}
#[repr(C)]
struct MemoryCounters {bytes:u32,faults:u32,peak_working:usize,working:usize,peak_paged:usize,paged:usize,
    peak_nonpaged:usize,nonpaged:usize,pagefile:usize,peak_pagefile:usize,private:usize}
#[derive(Clone,Copy,Default)]
struct Snapshot {qpc:i64,working:usize,peak_working:usize,private:usize,peak_private:usize}
fn clock()->i64 {let mut qpc=0;assert_ne!(unsafe{QueryPerformanceCounter(&mut qpc)},0);qpc}
fn cpu(thread:bool)->(u64,u64) {
    let (mut creation,mut exit,mut kernel,mut user)=(0,0,0,0);
    let ok=unsafe{if thread {GetThreadTimes(GetCurrentThread(),&mut creation,&mut exit,&mut kernel,&mut user)}
        else {GetProcessTimes(GetCurrentProcess(),&mut creation,&mut exit,&mut kernel,&mut user)}};
    assert_ne!(ok,0);(kernel+user,creation)
}
fn snapshot()->Snapshot {
    let mut c:MemoryCounters=unsafe{mem::zeroed()};c.bytes=mem::size_of::<MemoryCounters>() as u32;
    assert_ne!(unsafe{K32GetProcessMemoryInfo(GetCurrentProcess(),&mut c,c.bytes)},0);
    Snapshot{qpc:clock(),working:c.working,peak_working:c.peak_working,private:c.private,peak_private:c.peak_pagefile}
}
fn js(text:&str)->String {
    let mut out=String::from("\"");
    for c in text.chars(){match c {'"'=>out.push_str("\\\""),'\\'=>out.push_str("\\\\"),
        c if c<' '=>out.push_str(&format!("\\u{:04x}",c as u32)),c=>out.push(c)}}out.push('"');out
}
fn module_path(module:isize)->String {
    let mut p=vec![0u16;32768];let n=unsafe{GetModuleFileNameW(module,p.as_mut_ptr(),p.len() as u32)};
    assert!(n>0&&(n as usize)<p.len());String::from_utf16(&p[..n as usize]).unwrap()
}
fn clr()->[isize;3] {
    ["coreclr.dll","clr.dll","mscoree.dll"].map(|s|{let n:Vec<_>=s.encode_utf16().chain(Some(0)).collect();unsafe{GetModuleHandleW(n.as_ptr())}})
}
fn load(path:&str)->(isize,Kernel,usize) {
    let p:Vec<_>=path.encode_utf16().chain(Some(0)).collect();let m=unsafe{LoadLibraryW(p.as_ptr())};assert_ne!(m,0);
    let entry=unsafe{GetProcAddress(m,c"csv_scan".as_ptr().cast())};assert!(!entry.is_null());
    (m,unsafe{mem::transmute::<*mut (),Kernel>(entry)},entry as usize)
}
struct Input {units:Vec<u16>,args:[i32;9],calls:usize,expected:i32}
fn i32_read(r:&mut impl Read)->i32 {let mut b=[0;4];r.read_exact(&mut b).unwrap();i32::from_le_bytes(b)}
fn u16_read(r:&mut impl Read)->u16 {let mut b=[0;2];r.read_exact(&mut b).unwrap();u16::from_le_bytes(b)}
fn inputs(bytes:&[u8])->Vec<Input> {
    let mut r=bytes;let count=i32_read(&mut r);assert!(count>0&&count<=1000);
    let values=(0..count).map(|_|{
        let n=usize::try_from(i32_read(&mut r)).unwrap();let units=(0..n).map(|_|u16_read(&mut r)).collect();
        let args=std::array::from_fn(|_|i32_read(&mut r));let calls=usize::try_from(i32_read(&mut r)).unwrap();
        assert!(calls>0&&calls<=4096);assert!(args[0]==0||args[0]==1);
        Input{units,args,calls,expected:i32_read(&mut r)}
    }).collect();assert!(r.is_empty());values
}
fn unchanged(bytes:&[u8],values:&[Input]) {
    let mut r=bytes;assert_eq!(i32_read(&mut r) as usize,values.len());
    for c in values {
        assert_eq!(i32_read(&mut r) as usize,c.units.len());for &v in &c.units {assert_eq!(u16_read(&mut r),v);}
        for &v in &c.args {assert_eq!(i32_read(&mut r),v);}
        assert_eq!(i32_read(&mut r) as usize,c.calls);assert_eq!(i32_read(&mut r),c.expected);
    }
    assert!(r.is_empty());
}
#[inline(never)]
unsafe fn batch(kernel:Kernel,c:&Input,values:&mut [i32]) {
    let a=&c.args;let p=if c.units.is_empty(){ptr::null()}else{c.units.as_ptr()};
    for v in values {*v=unsafe{kernel(p,c.units.len() as i32,a[0],a[1],a[2],a[3],a[4],a[5],a[6],a[7],a[8])};}
}
fn calibrate(kernel:Kernel)->i32 {
    let value=unsafe{kernel(ptr::null(),0,0,59,34,34,0,-1,0,0,0)};
    assert_eq!(value,(-2128831035i32).wrapping_mul(16777619)^-2128831035);value
}
fn shuffled(n:usize,state:&mut u32)->Vec<usize> {
    let mut v:Vec<_>=(0..n).collect();for i in (1..n).rev(){*state=state.wrapping_mul(1664525).wrapping_add(1013904223);let j=*state as usize%(i+1);v.swap(i,j);}v
}
fn timing(args:&[String]) {
    assert_eq!(args.len(),7);assert_eq!(clr(),[0;3]);
    let bytes=fs::read(&args[4]).unwrap();let cases=inputs(&bytes);assert_eq!(cases.len(),28);
    let index:u32=args[5].parse().unwrap();let order=if index%2==0{[0,1]}else{[1,0]};
    let mut loaded=[None,None];for side in order{loaded[side]=Some(load(&args[2+side]));}
    let loaded=loaded.map(Option::unwrap);let calibration=loaded.map(|(_,f,_)|calibrate(f));
    let mut outputs:Vec<_>=cases.iter().map(|c|vec![i32::MIN;c.calls]).collect();
    for c in &cases {for (_,f,_) in loaded {for _ in 0..10 {let mut v=[0];unsafe{batch(f,c,&mut v)};assert_eq!(v[0],c.expected);}}}
    let mut frequency=0;assert_ne!(unsafe{QueryPerformanceFrequency(&mut frequency)},0);let _=cpu(true);let _=cpu(false);
    let entries=loaded.iter().enumerate().map(|(i,(m,_,entry))|format!("{{\"Name\":{},\"Base\":{},\"Export\":{},\"Path\":{}}}",
        js(["Sharpest","Rust"][i]),m,entry,js(&module_path(*m)))).collect::<Vec<_>>().join(",");
    let host=unsafe{GetModuleHandleW(ptr::null())};
    let meta=format!(concat!("{{\"Carrier\":\"Native\",\"ProcessIndex\":{},\"LoadOrder\":{:?},\"PID\":{},\"TID\":{},",
        "\"ProcessCreationFileTime\":{},\"Frequency\":{},\"StartQpc\":{},\"Host\":{},\"HostBase\":{},\"LoopEntry\":{},",
        "\"ClrModuleHandles\":{:?},\"Warmups\":10,\"Samples\":12,\"Calibrations\":{:?},\"Modules\":[{}]}}"),
        index,order,unsafe{GetCurrentProcessId()},unsafe{GetCurrentThreadId()},cpu(false).1,frequency,clock(),
        js(&module_path(host)),host,batch as *const () as usize,clr(),calibration,entries);
    let mut file=fs::OpenOptions::new().create_new(true).write(true).open(&args[6]).unwrap();
    file.write_all(b"SPCSV001").unwrap();file.write_all(&(meta.len() as u32).to_le_bytes()).unwrap();file.write_all(meta.as_bytes()).unwrap();
    let mut state=0x5EED9145u32+index;let mut rows=0u32;
    for sample in 0..12i32 {for c in shuffled(cases.len(),&mut state){for side in shuffled(2,&mut state){
        let input=&cases[c];let destination=&mut outputs[c];destination.fill(i32::MIN);
        let pc=cpu(false).0;let tc=cpu(true).0;let cpu_start=unsafe{GetCurrentProcessorNumber()};let start=clock();
        unsafe{batch(loaded[side].1,input,destination)};
        let end=clock();let cpu_end=unsafe{GetCurrentProcessorNumber()};let thread_cpu=cpu(true).0-tc;let process_cpu=cpu(false).0-pc;
        assert!(destination.iter().all(|&v|v==input.expected));
        for v in [c as i32,sample,side as i32,destination.len() as i32]{file.write_all(&v.to_le_bytes()).unwrap();}
        for v in [start,end,thread_cpu as i64,process_cpu as i64]{file.write_all(&v.to_le_bytes()).unwrap();}
        for v in [cpu_start,cpu_end]{file.write_all(&v.to_le_bytes()).unwrap();}
        let raw=unsafe{std::slice::from_raw_parts(destination.as_ptr().cast::<u8>(),destination.len()*4)};
        file.write_all(raw).unwrap();rows+=1;
    }}}
    unchanged(&bytes,&cases);assert_eq!(clr(),[0;3]);
    file.write_all(b"SPCSEND1").unwrap();file.write_all(&rows.to_le_bytes()).unwrap();file.write_all(&clock().to_le_bytes()).unwrap();
    for (m,_,_) in loaded{assert_ne!(unsafe{FreeLibrary(m)},0);}
}
fn memory(args:&[String]) {
    assert_eq!(args.len(),6);assert_eq!(clr(),[0;3]);let index:u32=args[4].parse().unwrap();
    let mut snapshots=[Snapshot::default();7];let mut warmup=[i32::MIN];let mut values=[i32::MIN;5];
    let mut module_units=[0u16;32768];
    let start=clock();snapshots[0]=snapshot();let bytes=fs::read(&args[3]).unwrap();let cases=inputs(&bytes);assert_eq!(cases.len(),1);
    snapshots[1]=snapshot();let loaded=if args[2]=="-"{None}else{Some(load(&args[2]))};
    let module_size=loaded.map_or(0,|(m,_,_)|unsafe{GetModuleFileNameW(m,module_units.as_mut_ptr(),module_units.len() as u32)} as usize);
    assert!(loaded.is_none()||module_size>0&&module_size<module_units.len());snapshots[2]=snapshot();
    let calibration=loaded.map(|(_,f,_)|calibrate(f));snapshots[3]=snapshot();
    if let Some((_,f,_))=loaded {unsafe{batch(f,&cases[0],&mut warmup)};assert_eq!(warmup[0],cases[0].expected);}
    snapshots[4]=snapshot();
    if let Some((_,f,_))=loaded {unsafe{batch(f,&cases[0],&mut values)};assert!(values.iter().all(|v|*v==cases[0].expected));}
    unchanged(&bytes,&cases);std::hint::black_box((&bytes,&cases,&warmup,&values));snapshots[5]=snapshot();
    if let Some((m,_,_))=loaded{assert_ne!(unsafe{FreeLibrary(m)},0);}snapshots[6]=snapshot();
    let end=clock();assert_eq!(clr(),[0;3]);let host=unsafe{GetModuleHandleW(ptr::null())};
    let path=if module_size==0 {"-".into()} else {String::from_utf16(&module_units[..module_size]).unwrap()};
    let stages=["BeforeRead","AfterRead","AfterLoad","AfterCalibration","AfterWarmup","AfterWork","AfterUnload"];
    let rows=snapshots.iter().zip(stages).map(|(s,stage)|format!("{{\"Stage\":{},\"Qpc\":{},\"WorkingSet\":{},\"PeakWorkingSet\":{},\"PrivateBytes\":{},\"PeakPrivateCommit\":{}}}",
        js(stage),s.qpc,s.working,s.peak_working,s.private,s.peak_private)).collect::<Vec<_>>().join(",");
    let record=format!(concat!("{{\"Carrier\":\"Native\",\"ProcessIndex\":{},\"PID\":{},\"ProcessCreationFileTime\":{},",
        "\"Host\":{},\"HostBase\":{},\"LoopEntry\":{},\"Binary\":{},\"ModuleBase\":{},\"Export\":{},",
        "\"InputPath\":{},\"InputBytes\":{},\"InputUnchanged\":true,\"StartQpc\":{},\"EndQpc\":{},",
        "\"MemoryApi\":\"K32GetProcessMemoryInfo/PROCESS_MEMORY_COUNTERS_EX\",\"ClrModuleHandles\":{:?},",
        "\"Calibration\":{},\"WarmupValues\":{},\"Values\":{},\"Snapshots\":[{}]}}"),
        index,unsafe{GetCurrentProcessId()},cpu(false).1,js(&module_path(host)),host,batch as *const () as usize,
        js(&path),loaded.map_or(0,|(m,_,_)|m),loaded.map_or(0,|(_,_,p)|p),js(&args[3]),bytes.len(),start,end,clr(),
        calibration.map_or("null".into(),|v|v.to_string()),if loaded.is_some(){format!("{:?}",warmup)}else{"null".into()},
        if loaded.is_some(){format!("{:?}",values)}else{"null".into()},rows);
    let mut file=fs::OpenOptions::new().create_new(true).write(true).open(&args[5]).unwrap();file.write_all(record.as_bytes()).unwrap();
}
fn main() {
    assert!(cfg!(target_os="windows")&&cfg!(target_arch="x86_64")&&cfg!(target_endian="little"));
    let args:Vec<_>=env::args().collect();match args.get(1).map(String::as_str){Some("time")=>timing(&args),Some("memory")=>memory(&args),_=>panic!("time or memory")}
}

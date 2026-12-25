use std::{env,fs,io::{Read,Write},mem,path::Path,ptr};

type Kernel=unsafe extern "C" fn(*const u8,i32,i32)->i32;
type OnceKernel=unsafe extern "C" fn(*const u8,i32,*mut i32,*mut i32,*mut i32)->i32;
#[link(name="kernel32")]
unsafe extern "system" {
    fn LoadLibraryW(path:*const u16)->isize;
    fn FreeLibrary(module:isize)->i32;
    fn GetProcAddress(module:isize,name:*const u8)->*mut ();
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
fn snapshot(stage:&str)->String {
    let mut c:MemoryCounters=unsafe{mem::zeroed()};c.bytes=mem::size_of::<MemoryCounters>() as u32;
    assert_ne!(unsafe{K32GetProcessMemoryInfo(GetCurrentProcess(),&mut c,mem::size_of::<MemoryCounters>() as u32)},0);
    format!("{{\"Stage\":{},\"WorkingSet\":{},\"PeakWorkingSet\":{},\"PrivateBytes\":{},\"PeakPrivateCommit\":{}}}",
        js(stage),c.working,c.peak_working,c.private,c.peak_pagefile)
}
fn memory(args:&[String]) {
    assert_eq!(args.len(),10);let index:u32=args[4].parse().unwrap();
    let expected:[i32;4]=std::array::from_fn(|i|args[i+6].parse().unwrap());
    let start=clock();let _=snapshot("probe");let mut stages=vec![snapshot("BeforeRead")];
    let data=fs::read(&args[3]).unwrap();stages.push(snapshot("AfterRead"));
    let module=if args[2]=="-"{0}else{
        let path:Vec<_>=args[2].encode_utf16().chain(Some(0)).collect();
        let module=unsafe{LoadLibraryW(path.as_ptr())};assert_ne!(module,0);module
    };
    let address=if module==0{ptr::null_mut()}else{unsafe{GetProcAddress(module,c"summarize_once".as_ptr().cast())}};
    assert!(module==0||!address.is_null());stages.push(snapshot("AfterLoad"));
    let mut warmup=[0i32;4];let mut actual=[0i32;4];
    if module!=0 {unsafe{batch_once(address,data.as_ptr(),data.len() as i32,&mut warmup)};assert_eq!(warmup,expected);}
    stages.push(snapshot("AfterWarmup"));
    if module!=0 {unsafe{batch_once(address,data.as_ptr(),data.len() as i32,&mut actual)};assert_eq!(actual,expected);}
    stages.push(snapshot("AfterWork"));
    std::hint::black_box(&data);assert_eq!(data,fs::read(&args[3]).unwrap());
    let output=if module==0{"null".into()}else{format!("{:?}",actual)};
    let warmup_output=if module==0{"null".into()}else{format!("{:?}",warmup)};
    let path=if module==0{"-".into()}else{module_path(module)};
    let record=format!(concat!("{{\"Carrier\":\"Native\",\"Interface\":\"once\",\"ProcessIndex\":{},\"PID\":{},",
        "\"ProcessCreationFileTime\":{},\"Host\":{},\"StartQpc\":{},\"EndQpc\":{},\"Binary\":{},\"ModuleBase\":{},",
        "\"Export\":{},\"InputPath\":{},\"InputBytes\":{},\"InputUnchanged\":true,\"WarmupValues\":{},\"Values\":{},\"Snapshots\":[{}]}}"),
        index,unsafe{GetCurrentProcessId()},cpu(false).1,js(&env::current_exe().unwrap().to_string_lossy()),start,clock(),js(&path),module,
        address as usize,js(&args[3]),data.len(),warmup_output,output,stages.join(","));
    fs::write(&args[5],record).unwrap();if module!=0{assert_ne!(unsafe{FreeLibrary(module)},0);}
}
struct Input {data:Vec<u8>,calls:usize,expected:[i32;4]}
fn read_i32(reader:&mut impl Read)->i32 {
    let mut b=[0;4];reader.read_exact(&mut b).unwrap();i32::from_le_bytes(b)
}
fn read_inputs(path:&str)->Vec<Input> {
    let bytes=fs::read(path).unwrap();let mut reader=&bytes[..];assert_eq!(read_i32(&mut reader),19);
    let mut inputs=Vec::new();
    for _ in 0..19 {
        let length=usize::try_from(read_i32(&mut reader)).unwrap();let calls=usize::try_from(read_i32(&mut reader)).unwrap();
        let expected=std::array::from_fn(|_|read_i32(&mut reader));let mut data=vec![0;length];reader.read_exact(&mut data).unwrap();
        inputs.push(Input{data,calls,expected});
    }
    assert!(reader.is_empty());inputs
}
fn clock()->i64 {let mut value=0;assert_ne!(unsafe{QueryPerformanceCounter(&mut value)},0);value}
fn cpu(thread:bool)->(u64,u64) {
    let (mut creation,mut exit,mut kernel,mut user)=(0,0,0,0);
    let ok=unsafe{if thread {GetThreadTimes(GetCurrentThread(),&mut creation,&mut exit,&mut kernel,&mut user)}
                 else {GetProcessTimes(GetCurrentProcess(),&mut creation,&mut exit,&mut kernel,&mut user)}};
    assert_ne!(ok,0);(kernel+user,creation)
}
fn shuffled(count:usize,state:&mut u32)->Vec<usize> {
    let mut values:Vec<_>=(0..count).collect();
    for i in (1..count).rev() {
        *state=state.wrapping_mul(1664525).wrapping_add(1013904223);let j=*state as usize%(i+1);values.swap(i,j);
    }
    values
}
#[inline(never)]
unsafe fn batch(kernel:Kernel,data:*const u8,length:i32,values:&mut [i32]) {
    for at in (0..values.len()).step_by(4) {
        values[at]=unsafe{kernel(data,length,0)};values[at+1]=unsafe{kernel(data,length,1)};
        values[at+2]=unsafe{kernel(data,length,2)};values[at+3]=unsafe{kernel(data,length,3)};
    }
}
#[inline(never)]
unsafe fn batch_once(address:*mut (),data:*const u8,length:i32,values:&mut [i32]) {
    let kernel:OnceKernel=unsafe{mem::transmute(address)};
    let output=values.as_mut_ptr();
    for at in (0..values.len()).step_by(4) {
        unsafe{*output.add(at)=kernel(data,length,output.add(at+1),output.add(at+2),output.add(at+3))};
    }
}
unsafe fn execute(once:bool,address:*mut (),data:*const u8,length:i32,values:&mut [i32]) {
    if once {unsafe{batch_once(address,data,length,values)}}
    else {unsafe{batch(mem::transmute::<*mut (),Kernel>(address),data,length,values)}}
}
fn check(values:&[i32],expected:&[i32;4]) {
    for (i,&value) in values.iter().enumerate(){assert_eq!(value,expected[i%4]);}
}
fn js(text:&str)->String {
    let mut out=String::from("\"");
    for c in text.chars(){match c {'"'=>out.push_str("\\\""),'\\'=>out.push_str("\\\\"),
        c if c<' '=>out.push_str(&format!("\\u{:04x}",c as u32)),c=>out.push(c)}}
    out.push('"');out
}
fn module_path(module:isize)->String {
    let mut path=vec![0u16;32768];let size=unsafe{GetModuleFileNameW(module,path.as_mut_ptr(),path.len() as u32)};
    assert!(size>0&&(size as usize)<path.len());String::from_utf16(&path[..size as usize]).unwrap()
}
fn main() {
    assert!(cfg!(target_os="windows")&&cfg!(target_arch="x86_64")&&cfg!(target_endian="little"));
    let args:Vec<_>=env::args().collect();
    if args.get(1).map(String::as_str)==Some("memory") {memory(&args);return;}
    assert!(args.len()==7||args.len()==8&&args[7]=="--single-pass");let once=args.len()==8;
    let inputs=read_inputs(&args[3]);let index:u32=args[4].parse().unwrap();let order:u32=args[5].parse().unwrap();
    let mut modules=[0isize;2];
    for i in if order==0 {[0,1]} else {[1,0]} {
        let path:Vec<_>=Path::new(&args[i+1]).as_os_str().to_string_lossy().encode_utf16().chain(Some(0)).collect();
        modules[i]=unsafe{LoadLibraryW(path.as_ptr())};assert_ne!(modules[i],0);
    }
    let addresses=modules.map(|m|unsafe{GetProcAddress(m,if once{c"summarize_once"}else{c"summarize"}.as_ptr().cast())});
    assert!(addresses.iter().all(|p|!p.is_null()));
    let mut outputs:Vec<_>=inputs.iter().map(|c|vec![0i32;c.calls*4]).collect();
    for c in &inputs {for &address in &addresses {for _ in 0..10 {
        let mut values=[0;4];unsafe{execute(once,address,if c.data.is_empty(){ptr::null()}else{c.data.as_ptr()},c.data.len() as i32,&mut values)};
        check(&values,&c.expected);
    }}}
    let mut frequency=0;assert_ne!(unsafe{QueryPerformanceFrequency(&mut frequency)},0);let _=cpu(true);let _=cpu(false);
    let paths=modules.map(module_path);
    let metadata=format!(concat!("{{\"Carrier\":\"Native\",\"ProcessIndex\":{},\"LoadOrder\":{},\"PID\":{},\"TID\":{},",
        "\"ProcessCreationFileTime\":{},\"Frequency\":{},\"StartQpc\":{},\"Host\":{},\"Runtime\":\"Rust native host\",",
        "\"ServerGC\":null,\"Warmups\":10,\"Samples\":12,\"CallsScale\":2,\"Interface\":{},",
        "\"Modules\":[{{\"Name\":\"Sharpest\",\"Base\":{},\"Export\":{},\"Path\":{}}},",
        "{{\"Name\":\"Rust\",\"Base\":{},\"Export\":{},\"Path\":{}}}],",
        "\"Loops\":[{{\"Mode\":\"native\",\"Entry\":{}}}],\"RuntimeOverrides\":null}}"),
        index,order,unsafe{GetCurrentProcessId()},unsafe{GetCurrentThreadId()},cpu(false).1,frequency,clock(),
        js(&env::current_exe().unwrap().to_string_lossy()),js(if once{"once"}else{"legacy"}),modules[0],addresses[0] as usize,js(&paths[0]),
        modules[1],addresses[1] as usize,js(&paths[1]),if once{batch_once as *const ()}else{batch as *const ()} as usize);
    let mut file=fs::OpenOptions::new().create_new(true).write(true).open(&args[6]).unwrap();
    file.write_all(b"SPPAIR01").unwrap();file.write_all(&(metadata.len() as u32).to_le_bytes()).unwrap();file.write_all(metadata.as_bytes()).unwrap();
    let mut state=0x5EED7811u32+index;let mut rows=0u32;
    for sample in 0..12u32 {
        for c in shuffled(inputs.len(),&mut state) {for impl_index in shuffled(2,&mut state) {
            let input=&inputs[c];let destination=&mut outputs[c];let pointer=if input.data.is_empty(){ptr::null()}else{input.data.as_ptr()};
            let process_start=cpu(false).0;let thread_start=cpu(true).0;let cpu_start=unsafe{GetCurrentProcessorNumber()};let start=clock();
            unsafe{execute(once,addresses[impl_index],pointer,input.data.len() as i32,destination)};
            let elapsed=clock()-start;let cpu_end=unsafe{GetCurrentProcessorNumber()};let thread_cpu=cpu(true).0-thread_start;let process_cpu=cpu(false).0-process_start;
            check(destination,&input.expected);
            for value in [c as u32,sample,2,impl_index as u32] {file.write_all(&value.to_le_bytes()).unwrap();}
            for value in [elapsed,thread_cpu as i64,process_cpu as i64] {file.write_all(&value.to_le_bytes()).unwrap();}
            for value in [cpu_start,cpu_end] {file.write_all(&value.to_le_bytes()).unwrap();}
            file.write_all(&(-1i64).to_le_bytes()).unwrap();
            for value in [-1i32,-1,-1,destination.len() as i32] {file.write_all(&value.to_le_bytes()).unwrap();}
            let raw=unsafe{std::slice::from_raw_parts(destination.as_ptr().cast::<u8>(),destination.len()*4)};
            file.write_all(raw).unwrap();rows+=1;
        }}
    }
    file.write_all(b"SPEND001").unwrap();file.write_all(&rows.to_le_bytes()).unwrap();file.write_all(&clock().to_le_bytes()).unwrap();
    let again=read_inputs(&args[3]);
    for (a,b) in inputs.iter().zip(&again) {assert_eq!(a.data,b.data);}
    for m in modules {assert_ne!(unsafe{FreeLibrary(m)},0);}
}

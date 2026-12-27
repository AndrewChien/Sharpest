use std::{env,fs,io::{Read,Write},mem,ptr};
type Kernel=unsafe extern "C" fn(i32,i32)->i32;
#[link(name="kernel32")]
unsafe extern "system" {
    fn LoadLibraryW(path:*const u16)->isize;
    fn FreeLibrary(module:isize)->i32;
    fn GetProcAddress(module:isize,name:*const u8)->*mut ();
    fn GetModuleFileNameW(module:isize,path:*mut u16,count:u32)->u32;
    fn GetModuleHandleW(name:*const u16)->isize;
    fn QueryPerformanceCounter(value:*mut i64)->i32;
    fn QueryPerformanceFrequency(value:*mut i64)->i32;
    fn GetCurrentProcessId()->u32;
    fn GetCurrentThreadId()->u32;
    fn GetCurrentProcessorNumber()->u32;
    fn GetCurrentProcess()->isize;
    fn GetCurrentThread()->isize;
    fn SetThreadAffinityMask(thread:isize,mask:usize)->usize;
    fn GetProcessTimes(process:isize,creation:*mut u64,exit:*mut u64,kernel:*mut u64,user:*mut u64)->i32;
    fn GetThreadTimes(thread:isize,creation:*mut u64,exit:*mut u64,kernel:*mut u64,user:*mut u64)->i32;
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
    for i in (1..count).rev() {*state=state.wrapping_mul(1664525).wrapping_add(1013904223);let j=*state as usize%(i+1);values.swap(i,j);}
    values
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
fn clr()->[isize;3] {
    ["coreclr.dll","clr.dll","mscoree.dll"].map(|s|{
        let name:Vec<_>=s.encode_utf16().chain(Some(0)).collect();unsafe{GetModuleHandleW(name.as_ptr())}
    })
}
#[derive(PartialEq,Eq)]
struct Input {export:usize,first:i32,seed:i32,flag:i32,calls:usize,expected:i32}
fn read_i32(reader:&mut impl Read)->i32 {let mut b=[0;4];reader.read_exact(&mut b).unwrap();i32::from_le_bytes(b)}
fn inputs(path:&str)->Vec<Input> {
    let bytes=fs::read(path).unwrap();let mut r=&bytes[..];let n=read_i32(&mut r);assert_eq!(n,84);
    let values=(0..n).map(|_|{
        let export=usize::try_from(read_i32(&mut r)).unwrap();assert!(export<12);
        let first=read_i32(&mut r);let seed=read_i32(&mut r);let flag=read_i32(&mut r);let calls=usize::try_from(read_i32(&mut r)).unwrap();
        assert!((1..=1048576).contains(&calls));Input{export,first,seed,flag,calls,expected:read_i32(&mut r)}
    }).collect();assert!(r.is_empty());values
}
#[inline(never)]
unsafe fn batch(kernel:Kernel,c:&Input,values:&mut [i32]) {
    for value in values {*value=unsafe{kernel(c.first,c.seed)};}
}
fn main() {
    assert!(cfg!(target_os="windows")&&cfg!(target_arch="x86_64")&&cfg!(target_endian="little"));
    assert_eq!(clr(),[0;3]);let args:Vec<_>=env::args().collect();assert_eq!(args.len(),8);
    let samples=16;
    let affinity=4usize;
    let previous_affinity=unsafe{SetThreadAffinityMask(GetCurrentThread(),affinity)};
    assert_ne!(previous_affinity,0);assert_eq!(unsafe{GetCurrentProcessorNumber()},2);
    let cases=inputs(&args[4]);let index:u32=args[5].parse().unwrap();let order:usize=args[6].parse().unwrap();
    let permutations=[[0,1,2],[2,1,0],[1,0,2],[2,0,1],[0,2,1],[1,2,0]];assert!(order<6);
    let mut modules=[0isize;3];
    for side in permutations[order] {
        let path:Vec<_>=args[side+1].encode_utf16().chain(Some(0)).collect();
        modules[side]=unsafe{LoadLibraryW(path.as_ptr())};assert_ne!(modules[side],0);
    }
    let addresses=modules.map(|m|[c"ints",c"ints_loop",c"bytes",c"bytes_loop",c"chars",c"chars_loop",c"bools",c"bools_loop",c"pairs",c"pairs_loop",c"nullable",c"nullable_loop"].map(|name|unsafe{GetProcAddress(m,name.as_ptr().cast())}));
    assert!(addresses.iter().flatten().all(|p|!p.is_null()));
    let kernels:[[Kernel;12];3]=addresses.map(|a|a.map(|p|unsafe{mem::transmute(p)}));
    let mut outputs:Vec<_>=cases.iter().map(|c|vec![i32::MIN;c.calls]).collect();
    for (c,values) in cases.iter().zip(&mut outputs) {for functions in kernels {for _ in 0..8 {
        unsafe{batch(functions[c.export],c,values)};assert!(values.iter().all(|&v|v==c.expected));
    }}}
    let mut frequency=0;assert_ne!(unsafe{QueryPerformanceFrequency(&mut frequency)},0);let _=cpu(true);let _=cpu(false);
    let entries=modules.iter().enumerate().map(|(side,&m)|format!("{{\"Name\":{},\"Base\":{},\"Exports\":{:?},\"Path\":{}}}",
        js(["before","after","rust"][side]),m,addresses[side].map(|p|p as usize),js(&module_path(m)))).collect::<Vec<_>>().join(",");
    let host=unsafe{GetModuleHandleW(ptr::null())};
    let metadata=format!(concat!("{{\"Carrier\":\"Native\",\"ProcessIndex\":{},\"LoadOrder\":{},\"PID\":{},\"TID\":{},",
        "\"ProcessCreationFileTime\":{},\"Frequency\":{},\"StartQpc\":{},\"Host\":{},\"HostBase\":{},\"LoopEntry\":{},",
        "\"ClrModuleHandles\":{:?},\"Warmups\":8,\"Samples\":{},\"AffinityMask\":{},\"PreviousAffinityMask\":{},\"Modules\":[{}]}}"),
        index,order,unsafe{GetCurrentProcessId()},unsafe{GetCurrentThreadId()},cpu(false).1,frequency,clock(),
        js(&module_path(host)),host,batch as *const () as usize,clr(),samples,affinity,previous_affinity,entries);
    let mut file=fs::OpenOptions::new().create_new(true).write(true).open(&args[7]).unwrap();
    file.write_all(b"REVR0199").unwrap();file.write_all(&(metadata.len() as u32).to_le_bytes()).unwrap();file.write_all(metadata.as_bytes()).unwrap();
    let mut state=0x5EED7811u32+index;let mut rows=0u32;
    for pair in 0..8 {for case in shuffled(cases.len(),&mut state) {
        let order=shuffled(3,&mut state);
        for turn in 0..2 {let sample=pair*2+turn;
        for &side in if turn==0{order.iter().collect::<Vec<_>>()}else{order.iter().rev().collect::<Vec<_>>()} {
        let c=&cases[case];let values=&mut outputs[case];values.fill(i32::MIN);
        let pc=cpu(false).0;let tc=cpu(true).0;let first_cpu=unsafe{GetCurrentProcessorNumber()};let start=clock();
        unsafe{batch(kernels[side][c.export],c,values)};
        let end=clock();let last_cpu=unsafe{GetCurrentProcessorNumber()};let thread_cpu=cpu(true).0-tc;let process_cpu=cpu(false).0-pc;
        assert!(values.iter().all(|&v|v==c.expected));
        for v in [case as i32,sample,side as i32,values.len() as i32] {file.write_all(&v.to_le_bytes()).unwrap();}
        for v in [start,end,thread_cpu as i64,process_cpu as i64] {file.write_all(&v.to_le_bytes()).unwrap();}
        for v in [first_cpu,last_cpu] {file.write_all(&v.to_le_bytes()).unwrap();}
        // Lossless RLE records all actual outputs after the timed interval.
        let mut runs:Vec<(i32,u32)>=Vec::new();
        for &value in values.iter() {
            if let Some(last)=runs.last_mut() { if last.0==value {last.1+=1;continue;} }
            runs.push((value,1));
        }
        file.write_all(&(runs.len() as u32).to_le_bytes()).unwrap();
        for (value,count) in runs {file.write_all(&value.to_le_bytes()).unwrap();file.write_all(&count.to_le_bytes()).unwrap();}
        rows+=1;
    }}}}
    assert!(cases==inputs(&args[4]));assert_eq!(clr(),[0;3]);
    file.write_all(b"OUTRTEND").unwrap();file.write_all(&rows.to_le_bytes()).unwrap();file.write_all(&clock().to_le_bytes()).unwrap();
    for module in modules {assert_ne!(unsafe{FreeLibrary(module)},0);}
    assert_ne!(unsafe{SetThreadAffinityMask(GetCurrentThread(),previous_affinity)},0);
}

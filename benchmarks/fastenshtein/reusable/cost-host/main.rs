use std::{env,fs,io::{Read,Write},mem,ptr};
type Kernel=unsafe extern "C" fn(*const u16,i32,*const u16,i32,i32,i32)->i32;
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
    for i in (1..count).rev() {
        *state=state.wrapping_mul(1664525).wrapping_add(1013904223);let j=*state as usize%(i+1);values.swap(i,j);
    }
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
fn clr_handles()->[isize;3] {
 ["coreclr.dll","clr.dll","mscoree.dll"].map(|s| {
  let name:Vec<_>=s.encode_utf16().chain(Some(0)).collect();unsafe{GetModuleHandleW(name.as_ptr())}
 })
}

struct Input {first:Vec<u16>,second:Vec<u16>,calls:usize,expected:i32,rounds:i32}
fn read_i32(reader:&mut impl Read)->i32 {
 let mut b=[0;4];reader.read_exact(&mut b).unwrap();i32::from_le_bytes(b)
}
fn read_units(reader:&mut impl Read)->Vec<u16> {
 let n=usize::try_from(read_i32(reader)).unwrap();let mut result=Vec::with_capacity(n);
 for _ in 0..n {let mut b=[0;2];reader.read_exact(&mut b).unwrap();result.push(u16::from_le_bytes(b));} result
}
fn read_inputs(path:&str)->Vec<Input> {
 let bytes=fs::read(path).unwrap();let mut r=&bytes[..];let n=read_i32(&mut r);assert_eq!(n,40);
 let result=(0..n).map(|_|{let first=read_units(&mut r);let second=read_units(&mut r);
  let calls=usize::try_from(read_i32(&mut r)).unwrap();let expected=read_i32(&mut r);let rounds=read_i32(&mut r);
  assert!(calls>0&&calls<=32768&&(rounds==1||rounds==16));Input{first,second,calls,expected,rounds}}).collect();assert!(r.is_empty());result
}
#[inline(never)]
unsafe fn batch(kernel:Kernel,c:&Input,values:&mut [i32]) {
 let a=if c.first.is_empty(){ptr::null()}else{c.first.as_ptr()};
 let b=if c.second.is_empty(){ptr::null()}else{c.second.as_ptr()};
 for value in values {*value=unsafe{kernel(a,c.first.len() as i32,b,c.second.len() as i32,c.expected,c.rounds)};}
}
fn main() {
 assert!(cfg!(target_os="windows")&&cfg!(target_arch="x86_64")&&cfg!(target_endian="little"));
 let args:Vec<_>=env::args().collect();assert_eq!(args.len(),8);
 let inputs=read_inputs(&args[4]);let index:u32=args[5].parse().unwrap();let order:usize=args[6].parse().unwrap();
 let load_order=[[0,1,2],[0,2,1],[1,0,2],[1,2,0],[2,0,1],[2,1,0]][order];
 let mut modules=[0isize;3];
 for i in load_order {
  let path:Vec<_>=args[i+1].encode_utf16().chain(Some(0)).collect();modules[i]=unsafe{LoadLibraryW(path.as_ptr())};assert_ne!(modules[i],0);
 }
 let addresses=modules.map(|m|unsafe{GetProcAddress(m,c"check".as_ptr().cast())});assert!(addresses.iter().all(|p|!p.is_null()));
 let kernels:[Kernel;3]=addresses.map(|a|unsafe{mem::transmute(a)});
 let calibration=kernels.map(|kernel|unsafe{kernel(ptr::null(),0,ptr::null(),0,1,1)});assert_eq!(calibration,[2;3]);
 let mut outputs:Vec<_>=inputs.iter().map(|c|vec![0;c.calls]).collect();
 for c in &inputs {for kernel in kernels {for _ in 0..10 {let mut one=[0];unsafe{batch(kernel,c,&mut one)};assert_eq!(one[0],0);}}}
 let mut frequency=0;assert_ne!(unsafe{QueryPerformanceFrequency(&mut frequency)},0);let _=cpu(true);let _=cpu(false);
 let paths=modules.map(module_path);
 let entries=(0..3).map(|i|format!("{{\"Name\":{},\"Base\":{},\"Export\":{},\"Path\":{}}}",
  js(["Sharpest","Rust","OldClass"][i]),modules[i],addresses[i] as usize,js(&paths[i]))).collect::<Vec<_>>().join(",");
 let metadata=format!(concat!("{{\"Carrier\":\"Native\",\"ProcessIndex\":{},\"LoadOrder\":{:?},\"PID\":{},\"TID\":{},",
  "\"ProcessCreationFileTime\":{},\"Frequency\":{},\"StartQpc\":{},\"Host\":{},\"HostBase\":{},\"LoopEntry\":{},\"ClrModuleHandles\":{:?},\"Warmups\":10,\"Samples\":12,",
  "\"Calibrations\":{:?},\"Modules\":[{}]}}"),
  index,load_order,unsafe{GetCurrentProcessId()},unsafe{GetCurrentThreadId()},cpu(false).1,frequency,clock(),
  js(&env::current_exe().unwrap().to_string_lossy()),unsafe{GetModuleHandleW(ptr::null())},batch as *const () as usize,clr_handles(),calibration,entries);
 let mut file=fs::OpenOptions::new().create_new(true).write(true).open(&args[7]).unwrap();
 file.write_all(b"SPREUSE1").unwrap();file.write_all(&(metadata.len() as u32).to_le_bytes()).unwrap();file.write_all(metadata.as_bytes()).unwrap();
 let mut state=0x5EED7821u32+index;let mut rows=0u32;
 for sample in 0..12i32 {for c in shuffled(inputs.len(),&mut state) {for side in shuffled(3,&mut state) {
  let input=&inputs[c];let destination=&mut outputs[c];destination.fill(i32::MIN);
  let process_start=cpu(false).0;let thread_start=cpu(true).0;let cpu_start=unsafe{GetCurrentProcessorNumber()};let start=clock();
  unsafe{batch(kernels[side],input,destination)};
  let end=clock();let cpu_end=unsafe{GetCurrentProcessorNumber()};let thread_cpu=cpu(true).0-thread_start;let process_cpu=cpu(false).0-process_start;
  assert!(destination.iter().all(|&v|v==0));
  for v in [c as i32,sample,side as i32,destination.len() as i32] {file.write_all(&v.to_le_bytes()).unwrap();}
  for v in [start,end,thread_cpu as i64,process_cpu as i64] {file.write_all(&v.to_le_bytes()).unwrap();}
  for v in [cpu_start,cpu_end] {file.write_all(&v.to_le_bytes()).unwrap();}
  let bytes=unsafe{std::slice::from_raw_parts(destination.as_ptr().cast::<u8>(),destination.len()*4)};file.write_all(bytes).unwrap();rows+=1;
 }}}
 file.write_all(b"SPREND01").unwrap();file.write_all(&rows.to_le_bytes()).unwrap();file.write_all(&clock().to_le_bytes()).unwrap();
 let again=read_inputs(&args[4]);for (a,b) in inputs.iter().zip(&again) {assert_eq!(a.first,b.first);assert_eq!(a.second,b.second);}
 assert_eq!(clr_handles(),[0;3]);
 for m in modules {assert_ne!(unsafe{FreeLibrary(m)},0);}
}

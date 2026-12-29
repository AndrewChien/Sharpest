use std::{env,fs,io::{Read,Write},mem,ptr};
#[path="../execution-observer/execution.rs"]
#[allow(dead_code)] // Shared observer also exposes standalone-control APIs.
mod execution;
type Kernel=unsafe extern "C" fn(*const u16,i32,*const u16,i32)->i32;
const ORDERS:[[usize;5];60]=[[0,1,2,3,4],[0,1,2,4,3],[0,1,3,2,4],[0,1,3,4,2],[0,1,4,2,3],[0,1,4,3,2],[0,2,1,3,4],[0,2,1,4,3],[0,2,3,1,4],[0,2,3,4,1],[0,2,4,1,3],[0,2,4,3,1],[0,3,1,2,4],[0,3,1,4,2],[0,3,2,1,4],[0,3,2,4,1],[0,3,4,1,2],[0,3,4,2,1],[0,4,1,2,3],[0,4,1,3,2],[0,4,2,1,3],[0,4,2,3,1],[0,4,3,1,2],[0,4,3,2,1],[1,0,2,3,4],[1,0,2,4,3],[1,0,3,2,4],[1,0,3,4,2],[1,0,4,2,3],[1,0,4,3,2],[1,2,0,3,4],[1,2,0,4,3],[1,2,3,0,4],[1,2,4,0,3],[1,3,0,2,4],[1,3,0,4,2],[1,3,2,0,4],[1,3,4,0,2],[1,4,0,2,3],[1,4,0,3,2],[1,4,2,0,3],[1,4,3,0,2],[2,0,1,3,4],[2,0,1,4,3],[2,0,3,1,4],[2,0,4,1,3],[2,1,0,3,4],[2,1,0,4,3],[2,1,3,0,4],[2,1,4,0,3],[2,3,0,1,4],[2,3,1,0,4],[2,4,0,1,3],[2,4,1,0,3],[3,0,1,2,4],[3,0,2,1,4],[3,1,0,2,4],[3,1,2,0,4],[3,2,0,1,4],[3,2,1,0,4]];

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
fn clock()->i64 {let mut v=0;assert_ne!(unsafe{QueryPerformanceCounter(&mut v)},0);v}
fn cpu(thread:bool)->(u64,u64) {
    let (mut c,mut e,mut k,mut u)=(0,0,0,0);
    let ok=unsafe{if thread{GetThreadTimes(GetCurrentThread(),&mut c,&mut e,&mut k,&mut u)}else{GetProcessTimes(GetCurrentProcess(),&mut c,&mut e,&mut k,&mut u)}};
    assert_ne!(ok,0);(k+u,c)
}
fn shuffled(count:usize,state:&mut u32)->Vec<usize> {
    let mut values:Vec<_>=(0..count).collect();
    for i in (1..count).rev(){*state=state.wrapping_mul(1664525).wrapping_add(1013904223);let j=*state as usize%(i+1);values.swap(i,j);}values
}
fn js(text:&str)->String {
    let mut out=String::from("\"");
    for c in text.chars(){match c{'"'=>out.push_str("\\\""),'\\'=>out.push_str("\\\\"),c if c<' '=>out.push_str(&format!("\\u{:04x}",c as u32)),c=>out.push(c)}}
    out.push('"');out
}
fn module_path(module:isize)->String {
    let mut path=vec![0u16;32768];let n=unsafe{GetModuleFileNameW(module,path.as_mut_ptr(),path.len() as u32)};
    assert!(n>0&&(n as usize)<path.len());String::from_utf16(&path[..n as usize]).unwrap()
}
fn clr()->[isize;3]{["coreclr.dll","clr.dll","mscoree.dll"].map(|s|{let n:Vec<_>=s.encode_utf16().chain(Some(0)).collect();unsafe{GetModuleHandleW(n.as_ptr())}})}
#[derive(PartialEq,Eq)]
struct Input {first:Vec<u16>,second:Vec<u16>,calls:usize,expected:i32}
fn read_i32(reader:&mut impl Read)->i32{let mut b=[0;4];reader.read_exact(&mut b).unwrap();i32::from_le_bytes(b)}
fn units(r:&mut impl Read)->Vec<u16>{
    let n=usize::try_from(read_i32(r)).unwrap();assert!(n<=16777216);
    (0..n).map(|_|{let mut b=[0;2];r.read_exact(&mut b).unwrap();u16::from_le_bytes(b)}).collect()
}
fn inputs(path:&str)->Vec<Input>{
    let bytes=fs::read(path).unwrap();let mut r=&bytes[..];assert_eq!(read_i32(&mut r),46);
    let values=(0..46).map(|_|{
        let first=units(&mut r);let second=units(&mut r);
        let calls=usize::try_from(read_i32(&mut r)).unwrap();assert!((48..=8388624).contains(&calls)&&calls%48==0);
        Input{first,second,calls,expected:read_i32(&mut r)}
    }).collect();assert!(r.is_empty());values
}
#[inline(never)]
unsafe fn batch(kernel:Kernel,c:&Input,values:&mut [i32]){
    let a=if c.first.is_empty(){ptr::null()}else{c.first.as_ptr()};
    let b=if c.second.is_empty(){ptr::null()}else{c.second.as_ptr()};
    for value in values{*value=unsafe{kernel(a,c.first.len() as i32,b,c.second.len() as i32)};}
}
fn write_json(file:&mut impl Write,value:&str){file.write_all(&(value.len() as u32).to_le_bytes()).unwrap();file.write_all(value.as_bytes()).unwrap();}
include!("../nested-fixed/mapping.rs");
fn remaining(path:&str)->isize{let wide:Vec<_>=path.encode_utf16().chain(Some(0)).collect();unsafe{GetModuleHandleW(wide.as_ptr())}}
fn main(){
    assert!(cfg!(target_os="windows")&&cfg!(target_arch="x86_64")&&cfg!(target_endian="little"));
    assert_eq!(clr(),[0;3]);let args:Vec<_>=env::args().collect();assert_eq!(args.len(),10);
    let smoke=match args[9].as_str(){"smoke"=>true,"formal"=>false,_=>panic!("mode")};
    let epochs=if smoke{1}else{5};let samples_per_epoch=if smoke{1}else{5};let samples=epochs*samples_per_epoch;let warmups=if smoke{1}else{8};
    let profile=execution::profile("guarded").unwrap();
    let guard=execution::Guard::enter(profile,true).unwrap();
    let observed=||{let s=execution::snapshot().unwrap();assert!(execution::active(&s,profile));s};
    let cases=inputs(&args[6]);let index:usize=args[7].parse().unwrap();assert!(index<7&&(!smoke||index==0));
    let capacity=cases.iter().map(|c|c.calls).max().unwrap();let mut outputs:Vec<_>=(0..5).map(|_|vec![i32::MIN;capacity]).collect();
    let mut frequency=0;assert_ne!(unsafe{QueryPerformanceFrequency(&mut frequency)},0);let _=cpu(true);let _=cpu(false);
    let host=unsafe{GetModuleHandleW(ptr::null())};
    let metadata=format!(concat!("{{\"Carrier\":\"Native\",\"Mode\":{},\"ProcessIndex\":{},\"PID\":{},\"TID\":{},\"ProcessCreationFileTime\":{},",
        "\"Frequency\":{},\"StartQpc\":{},\"Host\":{},\"HostBase\":{},\"LoopEntry\":{},\"ClrModuleHandles\":{:?},\"Warmups\":{},\"Samples\":{},",
        "\"Epochs\":{},\"SamplesPerEpoch\":{},\"AffinityMask\":4,\"PreviousAffinityMask\":{},\"ChunksPerSide\":48,\"OutputBuffers\":{:?},\"OutputCapacity\":{},",
        "\"Profile\":\"guarded\",\"Original\":{},\"Applied\":{}}}"),
        js(&args[9]),index,unsafe{GetCurrentProcessId()},unsafe{GetCurrentThreadId()},cpu(false).1,frequency,clock(),js(&module_path(host)),host,batch as *const () as usize,clr(),warmups,samples,epochs,samples_per_epoch,guard.original.settings.affinity.mask,
        outputs.iter().map(|v|v.as_ptr() as usize).collect::<Vec<_>>(),capacity,guard.original.json(),guard.applied.json());
    let mut file=fs::OpenOptions::new().create_new(true).write(true).open(&args[8]).unwrap();
    file.write_all(b"FSCH248A").unwrap();write_json(&mut file,&metadata);
    let mut state=0x5EED7811u32+index as u32;let mut groups=0u32;let mut chunks=0u32;
    for epoch in 0..epochs{
        let before_load=observed();
        let order=load_order(index,epoch);let mut modules=[0isize;5];
        for (slot,side) in order.into_iter().enumerate(){modules[side]=load_fixed(&fixed_path(&args[side+1],slot),slot);}
        let addresses=modules.map(|m|unsafe{GetProcAddress(m,c"distance".as_ptr().cast())});assert!(addresses.iter().all(|p|!p.is_null()));
        let kernels:[Kernel;5]=addresses.map(|p|unsafe{mem::transmute(p)});
        for c in &cases{for kernel in kernels{for _ in 0..warmups{unsafe{batch(kernel,c,&mut outputs[0][..1])};assert_eq!(outputs[0][0],c.expected);}}}
        let entries=modules.iter().enumerate().map(|(side,&m)|format!("{{\"Name\":{},\"Base\":{},\"Export\":{},\"Path\":{}}}",js(["before","duplicate","reference","after","rust"][side]),m,addresses[side] as usize,js(&module_path(m)))).collect::<Vec<_>>().join(",");
        let after_warmup=observed();
        write_json(&mut file,&format!("{{\"Epoch\":{},\"LoadOrder\":{:?},\"StartQpc\":{},\"Modules\":[{}],\"BeforeLoad\":{},\"AfterWarmup\":{}}}",epoch,order,clock(),entries,before_load.json(),after_warmup.json()));
        for sample in epoch*samples_per_epoch..(epoch+1)*samples_per_epoch{for case in shuffled(cases.len(),&mut state){
            let c=&cases[case];let chunk=c.calls/48;let rotation=(sample+case+index)%5;
            for values in &mut outputs{values[..c.calls].fill(!c.expected);}
            let mut clocks=Vec::with_capacity(240);let group_start=observed();let pc=cpu(false).0;let tc=cpu(true).0;let first_cpu=unsafe{GetCurrentProcessorNumber()};let begin=clock();let mut last=begin;
            for pair in 0..24{let order=ORDERS[(sample*24+pair+case+index)%60];for turn in 0..2{let offset=(pair*2+turn)*chunk;
                for position in 0..5{let side=order[if turn==0{position}else{4-position}];let slot=(side+rotation)%5;
                    let start=clock();unsafe{batch(kernels[side],c,&mut outputs[slot][offset..offset+chunk])};let finish=clock();
                    assert!(last<=start&&start<finish);clocks.push((side,offset,chunk,slot,start-last,finish-start));last=finish;
                }
            }}
            let last_cpu=unsafe{GetCurrentProcessorNumber()};let thread_cpu=cpu(true).0-tc;let process_cpu=cpu(false).0-pc;let group_end=observed();assert_eq!(first_cpu,2);assert_eq!(last_cpu,2);
            for values in &outputs{assert!(values[..c.calls].iter().all(|&v|v==c.expected));}
            for v in [case as i32,sample as i32]{file.write_all(&v.to_le_bytes()).unwrap();}
            for v in [begin,last,thread_cpu as i64,process_cpu as i64]{file.write_all(&v.to_le_bytes()).unwrap();}
            for v in [first_cpu,last_cpu]{file.write_all(&v.to_le_bytes()).unwrap();}
            for (side,offset,count,slot,gap,duration) in clocks{
                for v in [side,offset,count,slot]{file.write_all(&(v as i32).to_le_bytes()).unwrap();}
                for v in [gap,duration]{file.write_all(&v.to_le_bytes()).unwrap();}chunks+=1;
            }
            // Retain every output until all 240 chunks finish; no per-call validation is timed.
            for side in 0..5{let mut runs:Vec<(i32,u32)>=Vec::new();for &value in &outputs[(side+rotation)%5][..c.calls]{
                if let Some(last)=runs.last_mut(){if last.0==value{last.1+=1;continue;}}runs.push((value,1));
            }file.write_all(&(runs.len() as u32).to_le_bytes()).unwrap();for (value,count) in runs{file.write_all(&value.to_le_bytes()).unwrap();file.write_all(&count.to_le_bytes()).unwrap();}}
            write_json(&mut file,&format!("{{\"Case\":{},\"Sample\":{},\"Start\":{},\"End\":{}}}",case,sample,group_start.json(),group_end.json()));
            groups+=1;
        }}
        for side in order.into_iter().rev(){assert_ne!(unsafe{FreeLibrary(modules[side])},0);}
        let unloaded:[isize;5]=std::array::from_fn(|side|remaining(&fixed_path(&args[side+1],order.iter().position(|&s|s==side).unwrap())));assert_eq!(unloaded,[0;5]);assert_eq!(clr(),[0;3]);
        let after_unload=observed();
        write_json(&mut file,&format!("{{\"Epoch\":{},\"CompletedQpc\":{},\"UnloadedHandles\":{:?},\"ClrModuleHandles\":{:?},\"AfterUnload\":{}}}",epoch,clock(),unloaded,clr(),after_unload.json()));
    }
    assert!(cases==inputs(&args[6]));assert_eq!(clr(),[0;3]);
    let restored=guard.finish().unwrap();write_json(&mut file,&format!("{{\"Restored\":{}}}",restored.json()));
    file.write_all(b"FSCHEND!").unwrap();
    file.write_all(&groups.to_le_bytes()).unwrap();file.write_all(&chunks.to_le_bytes()).unwrap();file.write_all(&clock().to_le_bytes()).unwrap();
}

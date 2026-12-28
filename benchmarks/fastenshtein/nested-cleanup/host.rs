use std::{env,fs,io::{Read,Write},mem,ptr};
type Kernel=unsafe extern "C" fn(*const u16,i32,*const u16,i32)->i32;
const ORDERS:[[usize;5];60]=[[0,1,2,3,4],[0,1,2,4,3],[0,1,3,2,4],[0,1,3,4,2],[0,1,4,2,3],[0,1,4,3,2],[0,2,1,3,4],[0,2,1,4,3],[0,2,3,1,4],[0,2,3,4,1],[0,2,4,1,3],[0,2,4,3,1],[0,3,1,2,4],[0,3,1,4,2],[0,3,2,1,4],[0,3,2,4,1],[0,3,4,1,2],[0,3,4,2,1],[0,4,1,2,3],[0,4,1,3,2],[0,4,2,1,3],[0,4,2,3,1],[0,4,3,1,2],[0,4,3,2,1],[1,0,2,3,4],[1,0,2,4,3],[1,0,3,2,4],[1,0,3,4,2],[1,0,4,2,3],[1,0,4,3,2],[1,2,0,3,4],[1,2,0,4,3],[1,2,3,0,4],[1,2,4,0,3],[1,3,0,2,4],[1,3,0,4,2],[1,3,2,0,4],[1,3,4,0,2],[1,4,0,2,3],[1,4,0,3,2],[1,4,2,0,3],[1,4,3,0,2],[2,0,1,3,4],[2,0,1,4,3],[2,0,3,1,4],[2,0,4,1,3],[2,1,0,3,4],[2,1,0,4,3],[2,1,3,0,4],[2,1,4,0,3],[2,3,0,1,4],[2,3,1,0,4],[2,4,0,1,3],[2,4,1,0,3],[3,0,1,2,4],[3,0,2,1,4],[3,1,0,2,4],[3,1,2,0,4],[3,2,0,1,4],[3,2,1,0,4]];
const LOADS:[[usize;5];7]=[[0,1,2,3,4],[1,2,3,4,0],[2,3,4,0,1],[3,4,0,1,2],[4,0,1,2,3],[4,3,2,1,0],[0,4,3,2,1]];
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
    fn GetProcessAffinityMask(process:isize,process_mask:*mut usize,system_mask:*mut usize)->i32;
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
        let calls=usize::try_from(read_i32(&mut r)).unwrap();assert!((40..=8388640).contains(&calls)&&calls%40==0);
        Input{first,second,calls,expected:read_i32(&mut r)}
    }).collect();assert!(r.is_empty());values
}
#[inline(never)]
unsafe fn batch(kernel:Kernel,c:&Input,values:&mut [i32]){
    let a=if c.first.is_empty(){ptr::null()}else{c.first.as_ptr()};
    let b=if c.second.is_empty(){ptr::null()}else{c.second.as_ptr()};
    for value in values{*value=unsafe{kernel(a,c.first.len() as i32,b,c.second.len() as i32)};}
}
fn main(){
    assert!(cfg!(target_os="windows")&&cfg!(target_arch="x86_64")&&cfg!(target_endian="little"));
    assert_eq!(clr(),[0;3]);let args:Vec<_>=env::args().collect();assert_eq!(args.len(),10);
    let smoke=match args[9].as_str(){"smoke"=>true,"formal"=>false,_=>panic!("mode")};
    let samples=if smoke{1}else{15};let warmups=if smoke{1}else{8};
    let mut allowed=0usize;let mut system=0usize;assert_ne!(unsafe{GetProcessAffinityMask(GetCurrentProcess(),&mut allowed,&mut system)},0);assert_ne!(allowed&4,0);
    let old_affinity=unsafe{SetThreadAffinityMask(GetCurrentThread(),4)};assert_ne!(old_affinity,0);
    let cases=inputs(&args[6]);let index:usize=args[7].parse().unwrap();assert!(index<7&&(!smoke||index==0));let load=LOADS[index];
    let mut modules=[0isize;5];
    for side in load{let path:Vec<_>=args[side+1].encode_utf16().chain(Some(0)).collect();modules[side]=unsafe{LoadLibraryW(path.as_ptr())};assert_ne!(modules[side],0);}
    let addresses=modules.map(|m|unsafe{GetProcAddress(m,c"distance".as_ptr().cast())});
    assert!(addresses.iter().all(|p|!p.is_null()));let kernels:[Kernel;5]=addresses.map(|p|unsafe{mem::transmute(p)});
    let capacity=cases.iter().map(|c|c.calls).max().unwrap();let mut outputs:Vec<_>=(0..5).map(|_|vec![i32::MIN;capacity]).collect();
    for c in &cases{for kernel in kernels{for _ in 0..warmups{unsafe{batch(kernel,c,&mut outputs[0][..1])};assert_eq!(outputs[0][0],c.expected);}}}
    let mut frequency=0;assert_ne!(unsafe{QueryPerformanceFrequency(&mut frequency)},0);let _=cpu(true);let _=cpu(false);
    let entries=modules.iter().enumerate().map(|(side,&m)|format!("{{\"Name\":{},\"Base\":{},\"Export\":{},\"Path\":{}}}",js(["before","duplicate","reference","after","rust"][side]),m,addresses[side] as usize,js(&module_path(m)))).collect::<Vec<_>>().join(",");
    let host=unsafe{GetModuleHandleW(ptr::null())};
    let metadata=format!(concat!("{{\"Carrier\":\"Native\",\"Mode\":{},\"ProcessIndex\":{},\"LoadOrder\":{:?},\"PID\":{},\"TID\":{},\"ProcessCreationFileTime\":{},",
        "\"Frequency\":{},\"StartQpc\":{},\"Host\":{},\"HostBase\":{},\"LoopEntry\":{},\"ClrModuleHandles\":{:?},\"Warmups\":{},\"Samples\":{},",
        "\"AffinityMask\":4,\"PreviousAffinityMask\":{},\"ChunksPerSide\":40,\"OutputBuffers\":{:?},\"OutputCapacity\":{},\"Modules\":[{}]}}"),
        js(&args[9]),index,load,unsafe{GetCurrentProcessId()},unsafe{GetCurrentThreadId()},cpu(false).1,frequency,clock(),js(&module_path(host)),host,batch as *const () as usize,clr(),warmups,samples,old_affinity,
        outputs.iter().map(|v|v.as_ptr() as usize).collect::<Vec<_>>(),capacity,entries);
    let mut file=fs::OpenOptions::new().create_new(true).write(true).open(&args[8]).unwrap();
    file.write_all(b"FSCH243A").unwrap();file.write_all(&(metadata.len() as u32).to_le_bytes()).unwrap();file.write_all(metadata.as_bytes()).unwrap();
    let mut state=0x5EED7811u32+index as u32;let mut groups=0u32;let mut chunks=0u32;
    for sample in 0..samples{for case in shuffled(cases.len(),&mut state){
        let c=&cases[case];let chunk=c.calls/40;let rotation=(sample+case+index)%5;
        for values in &mut outputs{values[..c.calls].fill(!c.expected);}
        let mut clocks=Vec::with_capacity(200);let pc=cpu(false).0;let tc=cpu(true).0;let first_cpu=unsafe{GetCurrentProcessorNumber()};let begin=clock();let mut last=begin;
        for pair in 0..20{let order=ORDERS[(sample*20+pair+case+index)%60];for turn in 0..2{let offset=(pair*2+turn)*chunk;
            for position in 0..5{let side=order[if turn==0{position}else{4-position}];let slot=(side+rotation)%5;
                let start=clock();unsafe{batch(kernels[side],c,&mut outputs[slot][offset..offset+chunk])};let finish=clock();
                assert!(last<=start&&start<finish);clocks.push((side,offset,chunk,slot,start-last,finish-start));last=finish;
            }
        }}
        let last_cpu=unsafe{GetCurrentProcessorNumber()};let thread_cpu=cpu(true).0-tc;let process_cpu=cpu(false).0-pc;assert_eq!(first_cpu,2);assert_eq!(last_cpu,2);
        for values in &outputs{assert!(values[..c.calls].iter().all(|&v|v==c.expected));}
        for v in [case as i32,sample as i32]{file.write_all(&v.to_le_bytes()).unwrap();}
        for v in [begin,last,thread_cpu as i64,process_cpu as i64]{file.write_all(&v.to_le_bytes()).unwrap();}
        for v in [first_cpu,last_cpu]{file.write_all(&v.to_le_bytes()).unwrap();}
        for (side,offset,count,slot,gap,duration) in clocks{
            for v in [side,offset,count,slot]{file.write_all(&(v as i32).to_le_bytes()).unwrap();}
            for v in [gap,duration]{file.write_all(&v.to_le_bytes()).unwrap();}chunks+=1;
        }
        // All timed output slots are retained; validation and RLE occur after the 200 chunks.
        for side in 0..5{let mut runs:Vec<(i32,u32)>=Vec::new();for &value in &outputs[(side+rotation)%5][..c.calls]{
            if let Some(last)=runs.last_mut(){if last.0==value{last.1+=1;continue;}}runs.push((value,1));
        }file.write_all(&(runs.len() as u32).to_le_bytes()).unwrap();for (value,count) in runs{file.write_all(&value.to_le_bytes()).unwrap();file.write_all(&count.to_le_bytes()).unwrap();}}
        groups+=1;
    }}
    assert!(cases==inputs(&args[6]));assert_eq!(clr(),[0;3]);file.write_all(b"FSCHEND!").unwrap();
    file.write_all(&groups.to_le_bytes()).unwrap();file.write_all(&chunks.to_le_bytes()).unwrap();file.write_all(&clock().to_le_bytes()).unwrap();
    for module in modules{assert_ne!(unsafe{FreeLibrary(module)},0);}assert_ne!(unsafe{SetThreadAffinityMask(GetCurrentThread(),old_affinity)},0);
}

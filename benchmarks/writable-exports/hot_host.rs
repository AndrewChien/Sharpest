use std::{env,fs,io::{Read,Write},mem,ptr,slice};

type Kernel=unsafe extern "C" fn(*const u8,i32,*mut u8,i32,*mut i32,*mut i32)->i32;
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
const LIMIT:usize=64*1024*1024;
fn clock()->i64 {let mut value=0;assert_ne!(unsafe{QueryPerformanceCounter(&mut value)},0);value}
fn cpu(thread:bool)->(u64,u64) {
    let (mut creation,mut exit,mut kernel,mut user)=(0,0,0,0);
    assert_ne!(unsafe{if thread{GetThreadTimes(GetCurrentThread(),&mut creation,&mut exit,&mut kernel,&mut user)}
        else{GetProcessTimes(GetCurrentProcess(),&mut creation,&mut exit,&mut kernel,&mut user)}},0);
    (kernel+user,creation)
}
fn js(text:&str)->String {
    let mut out=String::from("\"");
    for c in text.chars(){match c{'"'=>out.push_str("\\\""),'\\'=>out.push_str("\\\\"),
        c if c<' '=>out.push_str(&format!("\\u{:04x}",c as u32)),c=>out.push(c)}}out.push('"');out
}
fn module_path(module:isize)->String {
    let mut path=vec![0u16;32768];let size=unsafe{GetModuleFileNameW(module,path.as_mut_ptr(),path.len() as u32)};
    assert!(size>0&&(size as usize)<path.len());String::from_utf16(&path[..size as usize]).unwrap()
}
fn clr()->[isize;3] {
    ["coreclr.dll","clr.dll","mscoree.dll"].map(|s|{let name:Vec<_>=s.encode_utf16().chain(Some(0)).collect();unsafe{GetModuleHandleW(name.as_ptr())}})
}
fn shuffled(count:usize,state:&mut u32)->Vec<usize> {
    let mut values:Vec<_>=(0..count).collect();
    for i in (1..count).rev(){*state=state.wrapping_mul(1664525).wrapping_add(1013904223);values.swap(i,((*state as u64*(i+1) as u64)>>32) as usize);}values
}
fn role_orders(index:u32,case:usize)->[[usize;4];6] {
    let basis=[[0,1,2,3],[0,2,3,1],[0,3,1,2],[1,0,3,2],[1,2,0,3],[2,0,1,3]];
    let mut state=(0x5EED8A10+index*50+case as u32)^0x9E3779B9;
    let labels=shuffled(4,&mut state);let pairs=shuffled(6,&mut state);
    std::array::from_fn(|i|{
        state=state.wrapping_mul(1664525).wrapping_add(1013904223);
        let mut order=basis[pairs[i]].map(|v|labels[v]);if state>>31!=0{order.reverse();}order
    })
}
fn bytes(units:&[u32])->&[u8] {unsafe{slice::from_raw_parts(units.as_ptr().cast(),units.len()*4)}}
fn bytes_mut(units:&mut [u32])->&mut [u8] {unsafe{slice::from_raw_parts_mut(units.as_mut_ptr().cast(),units.len()*4)}}
#[derive(Clone,Copy,Debug,PartialEq,Eq)]
#[repr(C)]
struct State{result:i32,written:i32,error:i32}
#[derive(Clone,Copy,Debug,PartialEq,Eq)]
struct Checked{state:State,check:i32}
struct Input{kind:usize,length:i32,capacity:i32,calls:usize,stride:usize,source:Vec<u32>,original:Vec<u8>,slot:Vec<u8>,expected:State}
impl Input {
    fn new(kind:usize,data:Vec<u8>,converted:Vec<u8>,error:i32,capacity:i32,calls:usize)->Self {
        assert!(kind<2&&capacity>=0&&error>=-1);let input_width=if kind==0{1}else{2};let output_width=3-input_width;
        assert_eq!(data.len()%input_width,0);assert_eq!(converted.len()%output_width,0);
        let length=i32::try_from(data.len()/input_width).unwrap();assert!(error<=length);
        let count=i32::try_from(converted.len()/output_width).unwrap();let valid=error==-1&&count<=capacity;
        let stride=(32+capacity as usize*output_width+3)&!3;
        assert!(calls>0&&64*stride+calls.checked_mul(mem::size_of::<State>()).unwrap()<=LIMIT);
        let mut source=vec![0xA5A5A5A5u32;(32+data.len()).div_ceil(4)];bytes_mut(&mut source)[16..16+data.len()].copy_from_slice(&data);
        let original=bytes(&source).to_vec();let mut slot=vec![0xA5;stride];
        if valid{slot[16..16+converted.len()].copy_from_slice(&converted);}
        Self{kind,length,capacity,calls,stride,source,original,slot,expected:State{result:i32::from(valid),written:if valid{count}else{0},error}}
    }
}
fn integer(reader:&mut impl Read)->i32 {let mut value=[0;4];reader.read_exact(&mut value).unwrap();i32::from_le_bytes(value)}
fn inputs(path:&str)->Vec<Input> {
    let content=fs::read(path).unwrap();let mut r=&content[..];assert_eq!(integer(&mut r),0x00890004);assert_eq!(integer(&mut r),50);
    let rows=(0..50).map(|_|{
        let kind=usize::try_from(integer(&mut r)).unwrap();assert!(kind<2);let error=integer(&mut r);
        let n=usize::try_from(integer(&mut r)).unwrap();let m=usize::try_from(integer(&mut r)).unwrap();let capacity=integer(&mut r);
        let calls=usize::try_from(integer(&mut r)).unwrap();assert!((128..=4194304).contains(&calls));
        let mut data=vec![0;n*if kind==0{1}else{2}];let mut converted=vec![0;m*if kind==0{2}else{1}];
        r.read_exact(&mut data).unwrap();r.read_exact(&mut converted).unwrap();Input::new(kind,data,converted,error,capacity,calls)
    }).collect();assert!(r.is_empty());rows
}
struct Pool{data:Vec<u32>,states:Vec<State>}
impl Pool {
    fn new(c:&Input,calls:usize)->Self {Self{data:vec![0;c.stride/4*calls.min(64)],states:vec![State{result:67,written:68,error:69};calls]}}
    fn reset(&mut self){self.data.fill(0xA5A5A5A5);self.states.fill(State{result:67,written:68,error:69});}
}
#[inline(never)]
unsafe fn batch(kernel:Kernel,c:&Input,pool:&mut Pool) {
    let source=if c.length==0{ptr::null()}else{unsafe{c.source.as_ptr().cast::<u8>().add(16)}};
    for (i,state) in pool.states.iter_mut().enumerate(){
        let start=(i&63)*c.stride/4;
        let slot=&mut pool.data[start..start+c.stride/4];
        let destination=if c.capacity==0{ptr::null_mut()}else{unsafe{slot.as_mut_ptr().cast::<u8>().add(16)}};
        state.result=unsafe{kernel(source,c.length,destination,c.capacity,&mut state.written,&mut state.error)};
    }
}
fn checked(c:&Input,pool:&Pool)->Vec<(Checked,u32)> {
    let source_ok=bytes(&c.source)==c.original;let mut runs:Vec<(Checked,u32)>=Vec::new();
    // Only the final ring contents can be checked; prior overwrites are not retained.
    let slots_ok=bytes(&pool.data).chunks_exact(c.stride).all(|slot|slot==c.slot);
    for &state in &pool.states{
        let check=i32::from(state.result!=c.expected.result)|i32::from(state.written!=c.expected.written)*2|
            i32::from(state.error!=c.expected.error)*4|i32::from(!slots_ok)*8|i32::from(!source_ok)*16;
        let value=Checked{state,check};
        if let Some(last)=runs.last_mut(){if last.0==value{last.1+=1;continue;}}
        runs.push((value,1));
    }runs
}
fn main() {
    assert!(cfg!(target_os="windows")&&cfg!(target_arch="x86_64")&&cfg!(target_endian="little"));assert_eq!(clr(),[0;3]);
    let args:Vec<_>=env::args().collect();assert_eq!(args.len(),9);let cases=inputs(&args[5]);let index:u32=args[6].parse().unwrap();assert!(index<7);
    let testing=args[7]=="check";assert!(testing||args[7]=="time");let previous=unsafe{SetThreadAffinityMask(GetCurrentThread(),4)};assert_ne!(previous,0);
    let permutations=[[0,1,2,3],[3,2,1,0],[1,2,3,0],[0,3,2,1],[2,3,0,1],[1,0,3,2],[3,0,1,2]];let order=permutations[index as usize%7];let mut modules=[0isize;4];
    for side in order{let path:Vec<_>=args[side+1].encode_utf16().chain(Some(0)).collect();modules[side]=unsafe{LoadLibraryW(path.as_ptr())};assert_ne!(modules[side],0);}
    let addresses=modules.map(|m|[c"decode",c"encode"].map(|n|unsafe{GetProcAddress(m,n.as_ptr().cast())}));assert!(addresses.iter().flatten().all(|p|!p.is_null()));
    let kernels:[[Kernel;2];4]=addresses.map(|a|a.map(|p|unsafe{mem::transmute(p)}));let mut frequency=0;assert_ne!(unsafe{QueryPerformanceFrequency(&mut frequency)},0);
    let host=unsafe{GetModuleHandleW(ptr::null())};let entries=modules.iter().enumerate().map(|(side,&m)|format!("{{\"Name\":{},\"Base\":{},\"Exports\":{:?},\"Path\":{}}}",
        js(["a","b","candidate","rust"][side]),m,addresses[side].map(|p|p as usize),js(&module_path(m)))).collect::<Vec<_>>().join(",");
    let warmups=if testing{0}else{2};let samples=12;
    let metadata=format!(concat!("{{\"Carrier\":\"Native\",\"Mode\":{},\"ProcessIndex\":{},\"LoadOrder\":{:?},\"PID\":{},\"TID\":{},",
        "\"ProcessCreationFileTime\":{},\"Frequency\":{},\"StartQpc\":{},\"Host\":{},\"HostBase\":{},\"LoopEntry\":{},",
        "\"ClrModuleHandles\":{:?},\"Warmups\":{},\"Samples\":{},\"RingSlots\":64,\"AffinityMask\":4,\"PreviousAffinityMask\":{},\"Modules\":[{}]}}"),
        js(&args[7]),index,order,unsafe{GetCurrentProcessId()},unsafe{GetCurrentThreadId()},cpu(false).1,frequency,clock(),js(&module_path(host)),host,
        batch as *const () as usize,clr(),warmups,samples,previous,entries);
    let mut file=fs::OpenOptions::new().create_new(true).write(true).open(&args[8]).unwrap();file.write_all(b"UTFHR220").unwrap();
    file.write_all(&(metadata.len() as u32).to_le_bytes()).unwrap();file.write_all(metadata.as_bytes()).unwrap();
    let mut random=0x5EED8A10u32+index;let mut rows=0u32;
    for pair in 0..6{for case in shuffled(cases.len(),&mut random){
        let c=&cases[case];let calls=if testing{128}else{c.calls};let mut pool=Pool::new(c,calls);
        if pair==0 {for functions in kernels{for _ in 0..warmups{pool.reset();unsafe{batch(functions[c.kind],c,&mut pool)};assert!(checked(c,&pool).iter().all(|r|r.0.check==0));}}}
        let order=role_orders(index,case)[pair];
        for sample in [pair*2,pair*2+1]{
            let mut sides=order;if sample%2!=0{sides.reverse();}
            for side in sides{
                pool.reset();let pc=cpu(false).0;let tc=cpu(true).0;let first_cpu=unsafe{GetCurrentProcessorNumber()};let start=clock();
                unsafe{batch(kernels[side][c.kind],c,&mut pool)};
                let end=clock();let last_cpu=unsafe{GetCurrentProcessorNumber()};let thread_cpu=cpu(true).0-tc;let process_cpu=cpu(false).0-pc;
                let runs=checked(c,&pool);
                for v in [case as i32,sample as i32,side as i32,calls as i32]{file.write_all(&v.to_le_bytes()).unwrap();}
                for v in [start,end,thread_cpu as i64,process_cpu as i64]{file.write_all(&v.to_le_bytes()).unwrap();}
                for v in [first_cpu,last_cpu]{file.write_all(&v.to_le_bytes()).unwrap();}
                file.write_all(&(runs.len() as u32).to_le_bytes()).unwrap();
                for (value,count) in &runs{for v in [value.state.result,value.state.written,value.state.error,value.check]{file.write_all(&v.to_le_bytes()).unwrap();}file.write_all(&count.to_le_bytes()).unwrap();}
                if runs.iter().any(|r|r.0.check!=0){file.flush().unwrap();eprintln!("Complete external buffer comparison failed: case={case}, sample={sample}, side={side}");std::process::exit(101);}
                rows+=1;
            }
        }
    }}
    file.write_all(b"UTFBFEND").unwrap();file.write_all(&rows.to_le_bytes()).unwrap();file.write_all(&clock().to_le_bytes()).unwrap();
    assert_eq!(clr(),[0;3]);for module in modules{assert_ne!(unsafe{FreeLibrary(module)},0);}assert_ne!(unsafe{SetThreadAffinityMask(GetCurrentThread(),previous)},0);
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test] fn every_case_role_position_and_directed_adjacency_is_balanced(){
        for index in 0..7{for case in 0..50{
            let mut positions=[[0;4];4];let mut adjacent=[[0;4];4];let mut distinct=std::collections::BTreeSet::new();
            for order in role_orders(index,case){let mut reverse=order;reverse.reverse();for roles in [order,reverse]{
                assert!(distinct.insert(roles));for (position,side) in roles.into_iter().enumerate(){positions[side][position]+=1;}
                for pair in roles.windows(2){adjacent[pair[0]][pair[1]]+=1;}
            }}
            assert_eq!(distinct.len(),12);assert_eq!(positions,[[3;4];4]);
            for (a,row) in adjacent.into_iter().enumerate(){for (b,count) in row.into_iter().enumerate(){assert_eq!(count,if a==b{0}else{3});}}
        }}
    }
    #[test] fn overwritten_intermediate_output_is_outside_observation_scope(){
        use std::sync::atomic::{AtomicUsize,Ordering};
        static CALLS:AtomicUsize=AtomicUsize::new(0);
        unsafe extern "C" fn overwrite(_: *const u8,_:i32,target:*mut u8,_:i32,written:*mut i32,error:*mut i32)->i32{
            let first=CALLS.fetch_add(1,Ordering::SeqCst)==0;
            unsafe{ptr::write(target.cast::<u16>(),if first{0}else{65});ptr::write(target.cast::<u16>().add(1),66);ptr::write(written,2);ptr::write(error,-1);}1
        }
        let c=Input::new(0,vec![65,66],vec![65,0,66,0],-1,4,128);let mut p=Pool::new(&c,128);p.reset();
        unsafe{batch(overwrite,&c,&mut p)};assert_eq!(CALLS.load(Ordering::SeqCst),128);
        assert!(checked(&c,&p).iter().all(|r|r.0.check==0));
    }
    fn fixture()->(Input,Pool){
        let c=Input::new(0,vec![65,66],vec![65,0,66,0],-1,4,128);let mut p=Pool::new(&c,3);p.reset();
        for (slot,state) in bytes_mut(&mut p.data).chunks_exact_mut(c.stride).zip(&mut p.states){slot.copy_from_slice(&c.slot);*state=c.expected;}(c,p)
    }
    #[test] fn final_ring_guards_payload_tail_are_checked(){
        let (c,p)=fixture();assert_eq!(checked(&c,&p),vec![(Checked{state:c.expected,check:0},3)]);
        for call in 0..3{for at in [0,15,16,19,20,c.stride-1]{let (_,mut p)=fixture();bytes_mut(&mut p.data)[call*c.stride+at]^=1;
            let rows=checked(&c,&p);assert_eq!(rows.iter().map(|r|r.1).sum::<u32>(),3);assert_eq!(rows.iter().filter(|r|r.0.check==8).map(|r|r.1).sum::<u32>(),3);}}
    }
    #[test] fn all_scalar_fields_and_source_guards_are_checked(){
        for call in 0..3{for field in 0..3{let (c,mut p)=fixture();match field{0=>p.states[call].result+=1,1=>p.states[call].written+=1,_=>p.states[call].error+=1};assert!(checked(&c,&p).iter().any(|r|r.0.check==1<<field));}}
        let (mut c,p)=fixture();c.source[0]^=1;assert!(checked(&c,&p).iter().all(|r|r.0.check==16));
    }
    #[test] fn failed_and_empty_calls_preserve_the_entire_slot(){
        for (data,converted,error,capacity) in [(vec![65],vec![65,0],-1,0),(vec![255],vec![],0,3),(vec![],vec![],-1,0)]{
            let c=Input::new(0,data,converted,error,capacity,128);let mut p=Pool::new(&c,3);p.reset();p.states.fill(c.expected);
            assert!(checked(&c,&p).iter().all(|r|r.0.check==0));bytes_mut(&mut p.data)[16]^=1;assert!(checked(&c,&p).iter().any(|r|r.0.check==8));
        }
    }
}

use std::{env,fs,io::{Read,Write},mem,ptr};

type Kernel=unsafe extern "C" fn(i32,i32,i32)->i32;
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
fn clock()->i64{let mut v=0;assert_ne!(unsafe{QueryPerformanceCounter(&mut v)},0);v}
fn cpu(thread:bool)->(u64,u64){
    let(mut c,mut e,mut k,mut u)=(0,0,0,0);
    assert_ne!(unsafe{if thread{GetThreadTimes(GetCurrentThread(),&mut c,&mut e,&mut k,&mut u)}else{GetProcessTimes(GetCurrentProcess(),&mut c,&mut e,&mut k,&mut u)}},0);(k+u,c)
}
fn js(s:&str)->String{
    let mut out=String::from("\"");for c in s.chars(){match c{'"'=>out.push_str("\\\""),'\\'=>out.push_str("\\\\"),c if c<' '=>out.push_str(&format!("\\u{:04x}",c as u32)),c=>out.push(c)}}out.push('"');out
}
fn module_path(module:isize)->String{
    let mut path=vec![0u16;32768];let n=unsafe{GetModuleFileNameW(module,path.as_mut_ptr(),path.len() as u32)};
    assert!(n>0&&(n as usize)<path.len());String::from_utf16(&path[..n as usize]).unwrap()
}
fn clr()->[isize;3]{["coreclr.dll","clr.dll","mscoree.dll"].map(|s|{let n:Vec<_>=s.encode_utf16().chain(Some(0)).collect();unsafe{GetModuleHandleW(n.as_ptr())}})}
#[derive(PartialEq,Eq)]
struct Input{export:usize,width:i32,index:i32,seed:i32,calls:usize,expected:i32}
fn i32_input(r:&mut impl Read)->i32{let mut b=[0;4];r.read_exact(&mut b).unwrap();i32::from_le_bytes(b)}
fn inputs(path:&str)->Vec<Input>{
    let bytes=fs::read(path).unwrap();let mut r=&bytes[..];assert_eq!(i32_input(&mut r),3);
    let rows=(0..3).map(|export|{
        assert_eq!(i32_input(&mut r),export);let width=i32_input(&mut r);let index=i32_input(&mut r);let seed=i32_input(&mut r);
        let calls=usize::try_from(i32_input(&mut r)).unwrap();assert_eq!(calls,131072);
        Input{export:export as usize,width,index,seed,calls,expected:i32_input(&mut r)}
    }).collect();assert!(r.is_empty());rows
}
#[inline(never)]
unsafe fn batch(kernel:Kernel,c:&Input,values:&mut [i32]){for value in values{*value=unsafe{kernel(c.width,c.index,c.seed)};}}
fn main(){
    assert!(cfg!(target_os="windows")&&cfg!(target_arch="x86_64")&&cfg!(target_endian="little"));assert_eq!(clr(),[0;3]);
    let args:Vec<_>=env::args().collect();assert_eq!(args.len(),7);
    let check=match args[6].as_str(){"check"=>true,"diagnostic"=>false,_=>panic!("mode")};let samples=if check{1}else{12};
    let process:usize=args[4].parse().unwrap();assert!(process<6&&(!check||process==0));
    let old=unsafe{SetThreadAffinityMask(GetCurrentThread(),4)};assert_ne!(old,0);
    let cases=inputs(&args[3]);let mut modules=[0isize;2];
    for offset in 0..2{let side=(offset+process)%2;let path:Vec<_>=args[side+1].encode_utf16().chain(Some(0)).collect();modules[side]=unsafe{LoadLibraryW(path.as_ptr())};assert_ne!(modules[side],0);}
    assert_ne!(modules[0],modules[1]);
    let addresses=modules.map(|m|[c"owned_grow",c"owned",c"scalar_grow"].map(|n|unsafe{GetProcAddress(m,n.as_ptr().cast())}));
    assert!(addresses.iter().flatten().all(|p|!p.is_null()));let kernels:[[Kernel;3];2]=addresses.map(|a|a.map(|p|unsafe{mem::transmute(p)}));
    let mut outputs:Vec<_>=(0..4).map(|_|vec![i32::MIN;131072]).collect();
    for c in &cases{for functions in kernels{for _ in 0..4{unsafe{batch(functions[c.export],c,&mut outputs[0])};assert!(outputs[0].iter().all(|&v|v==c.expected));}}}
    let mut frequency=0;assert_ne!(unsafe{QueryPerformanceFrequency(&mut frequency)},0);let _=cpu(true);let _=cpu(false);
    let entries=modules.iter().enumerate().map(|(i,&m)|format!("{{\"Path\":{},\"Base\":{},\"Exports\":{:?}}}",js(&module_path(m)),m,addresses[i].map(|p|p as usize))).collect::<Vec<_>>().join(",");
    let host=unsafe{GetModuleHandleW(ptr::null())};
    let metadata=format!(concat!("{{\"Mode\":{},\"ProcessIndex\":{},\"PID\":{},\"TID\":{},\"ProcessCreationFileTime\":{},\"Frequency\":{},\"StartQpc\":{},",
        "\"Host\":{},\"HostBase\":{},\"LoopEntry\":{},\"ClrModuleHandles\":{:?},\"Samples\":{},\"Warmups\":4,\"PreviousAffinityMask\":{},",
        "\"OutputBuffers\":{:?},\"OutputCapacity\":131072,\"Modules\":[{}]}}"),js(&args[6]),process,unsafe{GetCurrentProcessId()},unsafe{GetCurrentThreadId()},cpu(false).1,
        frequency,clock(),js(&module_path(host)),host,batch as *const () as usize,clr(),samples,old,outputs.iter().map(|v|v.as_ptr() as usize).collect::<Vec<_>>(),entries);
    let mut file=fs::OpenOptions::new().create_new(true).write(true).open(&args[5]).unwrap();
    file.write_all(b"LIDA263A").unwrap();file.write_all(&(metadata.len() as u32).to_le_bytes()).unwrap();file.write_all(metadata.as_bytes()).unwrap();
    let(mut state,mut groups,mut chunks)=(0x5EED2631u32+process as u32,0u32,0u32);
    for sample in 0..samples{
        let mut cells:Vec<_>=(0..12).collect();for i in (1..12).rev(){state=state.wrapping_mul(1664525).wrapping_add(1013904223);cells.swap(i,state as usize%(i+1));}
        for cell in cells{
            let c=&cases[cell/4];let parts=if cell%4<2{1}else{32};let distinct=cell%2==1;let count=c.calls/parts;
            let mapping=(sample/2+cell+process)%2;let reverse=(sample+cell+process)%2;let rotation=(sample+cell+process)%4;
            for values in &mut outputs{values.fill(!c.expected);}
            let mut clocks=Vec::with_capacity(parts*4);let pc=cpu(false).0;let tc=cpu(true).0;let first=unsafe{GetCurrentProcessorNumber()};let begin=clock();let mut last=begin;
            for part in 0..parts{for position in 0..4{
                let role=([0,1,1,0][position]+reverse)%2;let module=if distinct{(role+mapping)%2}else{mapping};let slot=(position+rotation)%4;let offset=part*count;
                let start=clock();unsafe{batch(kernels[module][c.export],c,&mut outputs[slot][offset..offset+count])};let end=clock();
                assert!(last<=start&&start<end);clocks.push((position,role,module,offset,count,start-last,end-start));last=end;
            }}
            let end_cpu=unsafe{GetCurrentProcessorNumber()};let thread=cpu(true).0-tc;let process_cpu=cpu(false).0-pc;assert_eq!(first,2);assert_eq!(end_cpu,2);
            for values in &outputs{assert!(values.iter().all(|&v|v==c.expected));}
            for v in [cell as i32,sample as i32]{file.write_all(&v.to_le_bytes()).unwrap();}for v in [begin,last,thread as i64,process_cpu as i64]{file.write_all(&v.to_le_bytes()).unwrap();}for v in [first,end_cpu]{file.write_all(&v.to_le_bytes()).unwrap();}
            for(position,role,module,offset,count,gap,duration)in clocks{for v in[position,role,module,offset,count]{file.write_all(&(v as i32).to_le_bytes()).unwrap();}for v in[gap,duration]{file.write_all(&v.to_le_bytes()).unwrap();}chunks+=1;}
            for position in 0..4{let mut runs:Vec<(i32,u32)>=Vec::new();for &value in &outputs[(position+rotation)%4]{if let Some(last)=runs.last_mut(){if last.0==value{last.1+=1;continue;}}runs.push((value,1));}
                file.write_all(&(runs.len() as u32).to_le_bytes()).unwrap();for(value,count)in runs{file.write_all(&value.to_le_bytes()).unwrap();file.write_all(&count.to_le_bytes()).unwrap();}}
            groups+=1;
        }
    }
    assert!(cases==inputs(&args[3]));assert_eq!(clr(),[0;3]);file.write_all(b"LIDAEND!").unwrap();file.write_all(&groups.to_le_bytes()).unwrap();file.write_all(&chunks.to_le_bytes()).unwrap();file.write_all(&clock().to_le_bytes()).unwrap();
    for module in modules{assert_ne!(unsafe{FreeLibrary(module)},0);}assert_ne!(unsafe{SetThreadAffinityMask(GetCurrentThread(),old)},0);
}

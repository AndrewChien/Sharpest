use std::{env,fs,io::{Read,Write},mem,ptr};

type Kernel=unsafe extern "C" fn(*const u8,i32,*const u8,i32,i32)->i32;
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
fn clock()->i64 {let mut v=0;assert_ne!(unsafe{QueryPerformanceCounter(&mut v)},0);v}
fn cpu(thread:bool)->(u64,u64) {
    let (mut creation,mut exit,mut kernel,mut user)=(0,0,0,0);
    let ok=unsafe{if thread {GetThreadTimes(GetCurrentThread(),&mut creation,&mut exit,&mut kernel,&mut user)}
                 else {GetProcessTimes(GetCurrentProcess(),&mut creation,&mut exit,&mut kernel,&mut user)}};
    assert_ne!(ok,0);(kernel+user,creation)
}
fn shuffled(count:usize,state:&mut u32)->Vec<usize> {
    let mut values:Vec<_>=(0..count).collect();
    for i in (1..count).rev(){*state=state.wrapping_mul(1664525).wrapping_add(1013904223);values.swap(i,*state as usize%(i+1));}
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
struct Input {kind:usize,error:i32,length:i32,expected_length:i32,calls:usize,source:Vec<u16>,expected:Vec<u16>}
fn read_i32(reader:&mut impl Read)->i32 {let mut b=[0;4];reader.read_exact(&mut b).unwrap();i32::from_le_bytes(b)}
fn buffer(reader:&mut impl Read,length:usize)->Vec<u16> {
    // Both byte and UTF-16 inputs have at least u16 alignment, including empty inputs.
    let mut bytes=vec![0;length];reader.read_exact(&mut bytes).unwrap();
    let mut units=vec![0u16;length.div_ceil(2).max(1)];
    for (i,&byte) in bytes.iter().enumerate(){units[i/2]|=(byte as u16)<<((i%2)*8);}units
}
fn inputs(path:&str)->Vec<Input> {
    let bytes=fs::read(path).unwrap();let mut r=&bytes[..];assert_eq!(read_i32(&mut r),0x00880001);assert_eq!(read_i32(&mut r),42);
    let values=(0..42).map(|_|{
        let kind=usize::try_from(read_i32(&mut r)).unwrap();assert!(kind<2);
        let error=read_i32(&mut r);let length=read_i32(&mut r);let expected_length=read_i32(&mut r);
        assert!(length>=0&&expected_length>=0);
        let calls=usize::try_from(read_i32(&mut r)).unwrap();assert!((128..=1048576).contains(&calls));
        let source=buffer(&mut r,length as usize*if kind==0{1}else{2});
        let expected=buffer(&mut r,expected_length as usize*if kind==0{2}else{1});
        Input{kind,error,length,expected_length,calls,source,expected}
    }).collect();assert!(r.is_empty());values
}
#[inline(never)]
unsafe fn batch(kernel:Kernel,c:&Input,values:&mut [i32]) {
    for value in values {*value=unsafe{kernel(c.source.as_ptr().cast(),c.length,c.expected.as_ptr().cast(),c.expected_length,c.error)};}
}
fn main() {
    assert!(cfg!(target_os="windows")&&cfg!(target_arch="x86_64")&&cfg!(target_endian="little"));
    assert_eq!(clr(),[0;3]);let args:Vec<_>=env::args().collect();assert_eq!(args.len(),8);
    let cases=inputs(&args[4]);let index:u32=args[5].parse().unwrap();assert!(index<7);
    let order_argument:usize=args[6].parse().unwrap();assert_eq!(order_argument,index as usize%6);
    let previous=unsafe{SetThreadAffinityMask(GetCurrentThread(),4)};assert_ne!(previous,0);
    let permutations=[[0,1,2],[2,1,0],[1,0,2],[2,0,1],[0,2,1],[1,2,0]];
    let mut modules=[0isize;3];let order=permutations[index as usize%6];
    for side in order {
        let path:Vec<_>=args[side+1].encode_utf16().chain(Some(0)).collect();
        modules[side]=unsafe{LoadLibraryW(path.as_ptr())};assert_ne!(modules[side],0);
    }
    let addresses=modules.map(|m|[c"decode",c"encode"].map(|n|unsafe{GetProcAddress(m,n.as_ptr().cast())}));
    assert!(addresses.iter().flatten().all(|p|!p.is_null()));
    let kernels:[[Kernel;2];3]=addresses.map(|a|a.map(|p|unsafe{mem::transmute(p)}));
    let mut outputs:Vec<_>=cases.iter().map(|c|vec![-1;c.calls]).collect();
    for (c,values) in cases.iter().zip(&mut outputs){for functions in kernels{for _ in 0..8{
        unsafe{batch(functions[c.kind],c,values)};assert!(values.iter().all(|&v|v==0));
    }}}
    let mut frequency=0;assert_ne!(unsafe{QueryPerformanceFrequency(&mut frequency)},0);let _=cpu(true);let _=cpu(false);
    let entries=modules.iter().enumerate().map(|(side,&m)|format!("{{\"Name\":{},\"Base\":{},\"Exports\":{:?},\"Path\":{}}}",
        js(["before","after","rust"][side]),m,addresses[side].map(|p|p as usize),js(&module_path(m)))).collect::<Vec<_>>().join(",");
    let host=unsafe{GetModuleHandleW(ptr::null())};
    let metadata=format!(concat!("{{\"Carrier\":\"Native\",\"ProcessIndex\":{},\"LoadOrder\":{:?},\"PID\":{},\"TID\":{},",
        "\"ProcessCreationFileTime\":{},\"Frequency\":{},\"StartQpc\":{},\"Host\":{},\"HostBase\":{},\"LoopEntry\":{},",
        "\"ClrModuleHandles\":{:?},\"Warmups\":8,\"Samples\":12,\"AffinityMask\":4,\"PreviousAffinityMask\":{},\"Modules\":[{}]}}"),
        index,order,unsafe{GetCurrentProcessId()},unsafe{GetCurrentThreadId()},cpu(false).1,frequency,clock(),
        js(&module_path(host)),host,batch as *const () as usize,clr(),previous,entries);
    let mut file=fs::OpenOptions::new().create_new(true).write(true).open(&args[7]).unwrap();
    file.write_all(b"UTFTR204").unwrap();file.write_all(&(metadata.len() as u32).to_le_bytes()).unwrap();file.write_all(metadata.as_bytes()).unwrap();
    let mut state=0x5EED8801u32+index;let mut rows=0u32;
    for pair in 0..6 {for case in shuffled(cases.len(),&mut state){
        let order=shuffled(3,&mut state);
        for sample in [pair*2,pair*2+1]{
            let sides=if sample%2==0{order.clone()}else{order.iter().copied().rev().collect()};
            for side in sides{
                let c=&cases[case];let values=&mut outputs[case];values.fill(-1);
                let pc=cpu(false).0;let tc=cpu(true).0;let first_cpu=unsafe{GetCurrentProcessorNumber()};let start=clock();
                unsafe{batch(kernels[side][c.kind],c,values)};
                let end=clock();let last_cpu=unsafe{GetCurrentProcessorNumber()};let thread_cpu=cpu(true).0-tc;let process_cpu=cpu(false).0-pc;
                assert!(values.iter().all(|&v|v==0));
                for v in [case as i32,sample,side as i32,values.len() as i32]{file.write_all(&v.to_le_bytes()).unwrap();}
                for v in [start,end,thread_cpu as i64,process_cpu as i64]{file.write_all(&v.to_le_bytes()).unwrap();}
                for v in [first_cpu,last_cpu]{file.write_all(&v.to_le_bytes()).unwrap();}
                // Every timed full-comparison status is retained, losslessly compressed after timing.
                let mut runs:Vec<(i32,u32)>=Vec::new();
                for &value in values.iter(){if let Some(last)=runs.last_mut(){if last.0==value{last.1+=1;continue;}}runs.push((value,1));}
                file.write_all(&(runs.len() as u32).to_le_bytes()).unwrap();
                for (value,count) in runs{file.write_all(&value.to_le_bytes()).unwrap();file.write_all(&count.to_le_bytes()).unwrap();}
                rows+=1;
            }
        }
    }}
    file.write_all(b"UTFTREND").unwrap();file.write_all(&rows.to_le_bytes()).unwrap();file.write_all(&clock().to_le_bytes()).unwrap();
    assert_eq!(clr(),[0;3]);for module in modules{assert_ne!(unsafe{FreeLibrary(module)},0);}
    assert_ne!(unsafe{SetThreadAffinityMask(GetCurrentThread(),previous)},0);
}

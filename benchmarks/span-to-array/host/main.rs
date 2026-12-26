use std::{env,fs,mem};

type Kernel=unsafe extern "C" fn(*const u16,i32,i32)->i32;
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
    fn GetCurrentThread()->isize;
    fn GetThreadTimes(thread:isize,creation:*mut u64,exit:*mut u64,kernel:*mut u64,user:*mut u64)->i32;
}
fn tick()->i64 {let mut q=0;assert_ne!(unsafe{QueryPerformanceCounter(&mut q)},0);q}
fn cpu()->(u64,u64) {
    let (mut creation,mut exit,mut kernel,mut user)=(0,0,0,0);
    assert_ne!(unsafe{GetThreadTimes(GetCurrentThread(),&mut creation,&mut exit,&mut kernel,&mut user)},0);
    (kernel+user,creation)
}
fn js(text:&str)->String {
    let mut s=String::from("\"");
    for c in text.chars(){match c {'"'=>s.push_str("\\\""),'\\'=>s.push_str("\\\\"),
        c if c<' '=>s.push_str(&format!("\\u{:04x}",c as u32)),c=>s.push(c)}}
    s.push('"');s
}
fn module_path(module:isize)->String {
    let mut p=vec![0u16;32768];let n=unsafe{GetModuleFileNameW(module,p.as_mut_ptr(),p.len() as u32)};
    assert!(n>0&&(n as usize)<p.len());String::from_utf16(&p[..n as usize]).unwrap()
}
fn batch(kernel:Kernel,input:&[u16],seed:i32,calls:usize,expected:i32)->(i64,u64) {
    // Allocate and check outside QPC. Recording each return remains inside the timed interval.
    let mut values=vec![0;calls];let start_cpu=cpu().0;let start=tick();
    for value in &mut values {*value=unsafe{kernel(input.as_ptr(),input.len() as i32,seed)}}
    let elapsed=tick()-start;let elapsed_cpu=cpu().0-start_cpu;
    assert!(values.iter().all(|&v|v==expected));std::hint::black_box(values);
    (elapsed,elapsed_cpu)
}
fn main() {
    let args:Vec<_>=env::args().collect();assert_eq!(args.len(),6);
    let index:usize=args[1].parse().unwrap();let mut frequency=0;
    assert_ne!(unsafe{QueryPerformanceFrequency(&mut frequency)},0);
    let mut modules=Vec::new();let mut kernels=Vec::new();let mut identities=Vec::new();
    for role in 0..3 {
        let path:Vec<_>=args[role+2].encode_utf16().chain(Some(0)).collect();
        let module=unsafe{LoadLibraryW(path.as_ptr())};assert_ne!(module,0);
        let pointer=unsafe{GetProcAddress(module,c"clone_scan".as_ptr().cast())};assert!(!pointer.is_null());
        modules.push(module);kernels.push(unsafe{mem::transmute::<*mut (),Kernel>(pointer)});
        identities.push(format!("{{\"Role\":{},\"Binary\":{},\"Base\":{},\"Export\":{}}}",role,js(&module_path(module)),module,pointer as usize));
    }
    let start=tick();let mut rows=Vec::new();let lengths=[0usize,1,7,8,31,64,257,1024,65536,1048576];
    // Every process measures every role; rotate case and role order deterministically.
    for visit in 0..lengths.len() {
        let case=(visit+index)%lengths.len();let length=lengths[case];let seed=37i32;
        let input:Vec<u16>=(0..length).map(|i|((i.wrapping_mul(40503).wrapping_add(17))&65535) as u16).collect();
        let expected=input.iter().fold(seed,|sum,&v|sum.wrapping_add(i32::from(v)^seed));
        let mut calls=1usize;
        loop {
            let elapsed=kernels.iter().map(|&f|batch(f,&input,seed,calls,expected).0).max().unwrap();
            if elapsed>=frequency/500||calls>=262144 {break}
            calls=(calls*2).min(262144);
        }
        for &kernel in &kernels {for _ in 0..5 {batch(kernel,&input,seed,calls,expected);}}
        for sample in 0..12 {
            for position in 0..3 {
                let role=(position+sample+index+case)%3;let cpu_before=unsafe{GetCurrentProcessorNumber()};
                let (qpc,thread_cpu)=batch(kernels[role],&input,seed,calls,expected);
                rows.push(format!(concat!("{{\"Case\":{},\"Length\":{},\"Sample\":{},\"Role\":{},\"Calls\":{},",
                    "\"Seed\":{},\"Expected\":{},\"VerifiedOutputs\":{},\"QpcTicks\":{},\"Thread100ns\":{},\"CpuBefore\":{},\"CpuAfter\":{}}}"),
                    case,length,sample,role,calls,seed,expected,calls,qpc,thread_cpu,cpu_before,unsafe{GetCurrentProcessorNumber()}));
            }
        }
        let again:Vec<u16>=(0..length).map(|i|((i.wrapping_mul(40503).wrapping_add(17))&65535) as u16).collect();
        assert_eq!(input,again);
    }
    let record=format!(concat!("{{\"ProcessIndex\":{},\"PID\":{},\"ThreadID\":{},\"CreationFileTime\":{},",
        "\"Frequency\":{},\"StartQpc\":{},\"EndQpc\":{},\"Host\":{},\"Roles\":[{}],\"Rows\":[{}],\"InputsUnchanged\":true}}"),
        index,unsafe{GetCurrentProcessId()},unsafe{GetCurrentThreadId()},cpu().1,frequency,start,tick(),
        js(&env::current_exe().unwrap().to_string_lossy()),identities.join(","),rows.join(","));
    for module in modules {assert_ne!(unsafe{FreeLibrary(module)},0);}
    fs::write(&args[5],record).unwrap();
}

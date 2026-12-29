use std::{env,ffi::c_void,fs,mem,ptr};

type Handle=isize;
#[repr(C)]
struct Startup {
    cb:u32,reserved:*mut u16,desktop:*mut u16,title:*mut u16,
    x:u32,y:u32,xsize:u32,ysize:u32,xcount:u32,ycount:u32,fill:u32,flags:u32,
    show:u16,reserved2:u16,bytes:*mut u8,input:Handle,output:Handle,error:Handle,
}
#[repr(C)]
struct Process {process:Handle,thread:Handle,pid:u32,tid:u32}
#[repr(C)]
struct Counters {
    cb:u32,faults:u32,peak_working:usize,working:usize,peak_paged:usize,paged:usize,
    peak_nonpaged:usize,nonpaged:usize,pagefile:usize,peak_pagefile:usize,private:usize,
}
#[repr(C)]
struct DebugEvent {kind:u32,pid:u32,tid:u32,info:[u64;20]}
#[link(name="kernel32")]
unsafe extern "system" {
    fn CreateProcessW(app:*const u16,command:*mut u16,pa:*const c_void,ta:*const c_void,inherit:i32,
        flags:u32,environment:*const c_void,cwd:*const u16,start:*mut Startup,process:*mut Process)->i32;
    fn WaitForSingleObject(handle:Handle,millis:u32)->u32;
    fn GetExitCodeProcess(handle:Handle,code:*mut u32)->i32;
    fn CloseHandle(handle:Handle)->i32;
    fn GetProcessTimes(handle:Handle,created:*mut u64,exited:*mut u64,kernel:*mut u64,user:*mut u64)->i32;
    fn QueryPerformanceCounter(value:*mut i64)->i32;
    fn QueryPerformanceFrequency(value:*mut i64)->i32;
    fn K32GetProcessMemoryInfo(process:Handle,counters:*mut Counters,size:u32)->i32;
    fn GetLastError()->u32;
    fn GetCurrentProcessId()->u32;
    fn GetModuleFileNameW(module:Handle,path:*mut u16,size:u32)->u32;
    fn WaitForDebugEventEx(event:*mut DebugEvent,millis:u32)->i32;
    fn ContinueDebugEvent(pid:u32,tid:u32,status:u32)->i32;
    fn GetFinalPathNameByHandleW(file:Handle,path:*mut u16,size:u32,flags:u32)->u32;
    fn GetSystemDirectoryW(path:*mut u16,size:u32)->u32;
    fn GetWindowsDirectoryW(path:*mut u16,size:u32)->u32;
    fn VirtualAlloc(address:*mut c_void,size:usize,kind:u32,protect:u32)->*mut c_void;
    fn VirtualFree(address:*mut c_void,size:usize,kind:u32)->i32;
    fn GetCurrentProcess()->Handle;
}
fn ok(value:i32){assert_ne!(value,0,"Win32 error {}",unsafe{GetLastError()});}
fn clock()->i64 {let mut q=0;ok(unsafe{QueryPerformanceCounter(&mut q)});q}
fn js(value:&str)->String {
    let mut s=String::from("\"");
    for c in value.chars(){match c{'"'=>s.push_str("\\\""),'\\'=>s.push_str("\\\\"),
        c if c<' '=>s.push_str(&format!("\\u{:04x}",c as u32)),c=>s.push(c)}}
    s.push('"');s
}
fn wide(value:&str)->Vec<u16>{value.encode_utf16().chain(Some(0)).collect()}
fn path(file:Handle)->String {
    assert_ne!(file,0,"A debug image file handle is required for dependency identity");
    let mut out=[0u16;32768];let n=unsafe{GetFinalPathNameByHandleW(file,out.as_mut_ptr(),out.len() as u32,0)} as usize;
    assert!(n>0&&n<out.len(),"Image path query failed");String::from_utf16(&out[..n]).unwrap()
}
fn counters(handle:Handle)->Counters {
    let mut c:Counters=unsafe{mem::zeroed()};c.cb=mem::size_of::<Counters>() as u32;
    ok(unsafe{K32GetProcessMemoryInfo(handle,&mut c,c.cb)});c
}
fn system_path(windows:bool)->String {
    let mut p=[0u16;32768];let n=unsafe{if windows{GetWindowsDirectoryW(p.as_mut_ptr(),p.len() as u32)}
        else{GetSystemDirectoryW(p.as_mut_ptr(),p.len() as u32)}} as usize;
    assert!(n>0&&n<p.len());String::from_utf16(&p[..n]).unwrap()
}
fn main(){
    assert!(cfg!(target_os="windows")&&cfg!(target_arch="x86_64"));
    assert_eq!(mem::size_of::<DebugEvent>(),176);assert_eq!(mem::size_of::<Startup>(),104);
    let args:Vec<_>=env::args().collect();
    if args.len()==2&&args[1]=="calibrate"{
        let before=counters(unsafe{GetCurrentProcess()});let size=16*1024*1024;
        let data=unsafe{VirtualAlloc(ptr::null_mut(),size,0x3000,4)} as *mut u8;assert!(!data.is_null());
        for i in (0..size).step_by(4096){unsafe{ptr::write_volatile(data.add(i),7)}}
        let during=counters(unsafe{GetCurrentProcess()});ok(unsafe{VirtualFree(data as _,0,0x8000)});
        let after=counters(unsafe{GetCurrentProcess()});
        assert!(during.private>=before.private+size&&during.working>=before.working+size);
        assert!(after.private+size<=during.private&&after.peak_working>=during.peak_working);
        println!("{{\"Passed\":true,\"Bytes\":{size},\"BeforePrivate\":{},\"DuringPrivate\":{},\"AfterPrivate\":{}}}",before.private,during.private,after.private);return;
    }
    if args.len()==2&&args[1]=="metadata"{
        println!("{{\"SystemDirectory\":{},\"WindowsDirectory\":{}}}",js(&system_path(false)),js(&system_path(true)));return;
    }
    assert_eq!(args.len(),4);let debug=args[1]=="dependencies";assert!(debug||args[1]=="launch");
    let app=wide(&args[2]);let mut command=wide(&format!("\"{}\"",args[2]));
    let mut startup:Startup=unsafe{mem::zeroed()};startup.cb=mem::size_of::<Startup>() as u32;
    let mut process:Process=unsafe{mem::zeroed()};let mut frequency=0;ok(unsafe{QueryPerformanceFrequency(&mut frequency)});
    let start=clock();ok(unsafe{CreateProcessW(app.as_ptr(),command.as_mut_ptr(),ptr::null(),ptr::null(),0,
        0x08000000|if debug{2}else{0},ptr::null(),ptr::null(),&mut startup,&mut process)});let created_qpc=clock();
    let mut events=Vec::new();let mut debug_exit=None;let mut breakpoint=false;
    if debug{
        loop{
            let mut event:DebugEvent=unsafe{mem::zeroed()};ok(unsafe{WaitForDebugEventEx(&mut event,30000)});
            assert_eq!(event.pid,process.pid);let mut status=0x00010002;
            match event.kind{
                3|6=>{
                    let file=event.info[0] as Handle;let name=path(file);ok(unsafe{CloseHandle(file)});
                    let base=event.info[if event.kind==3{3}else{1}];
                    events.push(format!("{{\"Kind\":{},\"Base\":{},\"Path\":{}}}",event.kind,base,js(&name)));
                },
                5=>{debug_exit=Some(event.info[0] as u32);},
                1=>{
                    let code=event.info[0] as u32;let first=event.info[19] as u32;
                    if code==0x80000003&&first==1&&!breakpoint{breakpoint=true;}
                    else{status=0x80010001;}
                    events.push(format!("{{\"Kind\":1,\"Exception\":{code},\"FirstChance\":{first}}}"));
                },
                2|4|7|8=>{},_=>panic!("Unexpected debug event {}",event.kind),
            }
            ok(unsafe{ContinueDebugEvent(event.pid,event.tid,status)});
            if debug_exit.is_some(){break;}
        }
    }
    assert_eq!(unsafe{WaitForSingleObject(process.process,30000)},0);let end=clock();
    let mut exit=0;ok(unsafe{GetExitCodeProcess(process.process,&mut exit)});
    if debug{assert_eq!(debug_exit,Some(exit));assert!(breakpoint);}
    let mut created=0;let mut exited=0;let mut kernel=0;let mut user=0;
    ok(unsafe{GetProcessTimes(process.process,&mut created,&mut exited,&mut kernel,&mut user)});
    let memory=if debug{String::from("null")}else{
        let c=counters(process.process);
        format!("{{\"PeakWorkingSet\":{},\"PeakCommit\":{},\"PageFaultCount\":{},\"PostExitWorkingSet\":{},\"PostExitPrivate\":{}}}",c.peak_working,c.peak_pagefile,c.faults,c.working,c.private)
    };
    ok(unsafe{CloseHandle(process.thread)});ok(unsafe{CloseHandle(process.process)});
    let mut host=[0u16;32768];let n=unsafe{GetModuleFileNameW(0,host.as_mut_ptr(),host.len() as u32)} as usize;assert!(n>0&&n<host.len());
    let result=format!("{{\"Revision\":1,\"Mode\":{},\"Host\":{},\"HostPID\":{},\"Executable\":{},\"PID\":{},\"TID\":{},\"ExitCode\":{},\"QpcFrequency\":{},\"Qpc\":[{},{},{}],\"CreationFileTime\":{},\"ExitFileTime\":{},\"Kernel100ns\":{},\"User100ns\":{},\"Memory\":{},\"DebugEvents\":[{}]}}",
        js(&args[1]),js(&String::from_utf16(&host[..n]).unwrap()),unsafe{GetCurrentProcessId()},js(&args[2]),process.pid,process.tid,exit,frequency,start,created_qpc,end,created,exited,kernel,user,memory,events.join(","));
    fs::write(&args[3],result).unwrap();assert_eq!(exit,0,"Unexpected target exit code");
}

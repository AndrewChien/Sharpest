use std::{env,fs,io::{Read,Write,BufWriter},mem,ptr};
#[path="../fastenshtein/execution-observer/execution.rs"]
#[allow(dead_code)]
mod execution;
type Kernel=unsafe extern "C" fn(*const u16,i32,i32,i32,i32,i32,i32,i32,i32,i32,i32)->i32;
#[link(name="kernel32")]
unsafe extern "system" {
    fn LoadLibraryW(path:*const u16)->isize;
    fn FreeLibrary(module:isize)->i32;
    fn GetProcAddress(module:isize,name:*const u8)->*mut ();
    fn GetModuleFileNameW(module:isize,path:*mut u16,count:u32)->u32;
    fn GetModuleHandleW(name:*const u16)->isize;
}
fn clock()->i64 {execution::clock().unwrap()}
fn observation(file:&mut impl Write,value:&execution::Snapshot) {
    let text=value.json();file.write_all(&(text.len() as u32).to_le_bytes()).unwrap();file.write_all(text.as_bytes()).unwrap();
}
fn js(text:&str)->String {
    let mut out=String::from("\"");
    for c in text.chars(){match c{'"'=>out.push_str("\\\""),'\\'=>out.push_str("\\\\"),
        c if c<' '=>out.push_str(&format!("\\u{:04x}",c as u32)),c=>out.push(c)}}out.push('"');out
}
fn path(module:isize)->String {
    let mut v=vec![0u16;32768];let n=unsafe{GetModuleFileNameW(module,v.as_mut_ptr(),v.len() as u32)};
    assert!(n>0&&(n as usize)<v.len());String::from_utf16(&v[..n as usize]).unwrap()
}
fn clr()->[isize;3] {
    ["coreclr.dll","clr.dll","mscoree.dll"].map(|s|{let n:Vec<_>=s.encode_utf16().chain(Some(0)).collect();unsafe{GetModuleHandleW(n.as_ptr())}})
}
fn shuffled(n:usize,state:&mut u32)->Vec<usize> {
    let mut v:Vec<_>=(0..n).collect();
    for i in (1..n).rev(){*state=state.wrapping_mul(1664525).wrapping_add(1013904223);v.swap(i,((*state as u64*(i+1) as u64)>>32) as usize);}v
}
fn orders(index:u32,case:usize)->[[usize;6];6] {
    let basis: [[usize;6];6]=std::array::from_fn(|r| [0,1,5,2,4,3].map(|v|(v+r)%6));
    let mut state=(0x2900AA10+index*32+case as u32)^0x9E3779B9;
    let labels=shuffled(6,&mut state);let pairs=shuffled(6,&mut state);
    std::array::from_fn(|i|{state=state.wrapping_mul(1664525).wrapping_add(1013904223);let mut v=basis[pairs[i]].map(|r|labels[r]);if state>>31!=0{v.reverse();}v})
}
#[derive(PartialEq,Eq)]
struct Input {units:Vec<u16>,args:[i32;9],calls:usize,expected:i32}
fn integer(r:&mut impl Read)->i32 {let mut v=[0;4];r.read_exact(&mut v).unwrap();i32::from_le_bytes(v)}
fn inputs(file:&str)->Vec<Input> {
    let bytes=fs::read(file).unwrap();let mut r=&bytes[..];assert_eq!(integer(&mut r),32);
    let cases=(0..32).map(|_|{
        let length=usize::try_from(integer(&mut r)).unwrap();assert!(length<=i32::MAX as usize&&length<=r.len()/2);
        let units=(0..length).map(|_|{let mut b=[0;2];r.read_exact(&mut b).unwrap();u16::from_le_bytes(b)}).collect();
        let args=std::array::from_fn(|_|integer(&mut r));let calls=usize::try_from(integer(&mut r)).unwrap();
        let expected=integer(&mut r);assert!(calls>0&&(calls+8)*4<=64*1024*1024);assert!(args[0]==0||args[0]==1);
        Input{units,args,calls,expected}
    }).collect();assert!(r.is_empty());cases
}
#[inline(never)]
unsafe fn batch(kernel:Kernel,c:&Input,values:&mut [i32]) {
    let a=&c.args;let p=if c.units.is_empty(){ptr::null()}else{c.units.as_ptr()};
    for v in values {*v=unsafe{kernel(p,c.units.len() as i32,a[0],a[1],a[2],a[3],a[4],a[5],a[6],a[7],a[8])};}
}
fn check(data:&[i32],c:&Input) {
    assert!(data[..4].iter().chain(&data[data.len()-4..]).all(|&v|v==0x5A5A5A5A));
    assert!(data[4..data.len()-4].iter().all(|&v|v==c.expected),"Every logical result must match");
}
fn main() {
    assert!(cfg!(target_os="windows")&&cfg!(target_arch="x86_64")&&cfg!(target_endian="little"));assert_eq!(clr(),[0;3]);
    let args:Vec<_>=env::args().collect();assert_eq!(args.len(),12);let cases=inputs(&args[7]);
    for i in [1,3,5]{assert_eq!(args[i],args[i+1],"A/A must use the same path");}
    let index:u32=args[8].parse().unwrap();assert!(index<7);let testing=args[9]=="check";assert!(testing||args[9]=="time");
    let profile=execution::profile(&args[11]).unwrap();let guard=execution::Guard::enter(profile,true).unwrap();
    let previous=guard.original.settings.affinity.mask;
    let observed=||{let value=execution::snapshot().unwrap();assert!(execution::active(&value,profile));assert_eq!(value.settings,guard.applied.settings);value};
    let warmups=if testing{0}else{2};let samples=if testing{2}else{12};
    let load_order=if index==6{[5,4,3,2,1,0]}else{std::array::from_fn(|j|(index as usize+j)%6)};
    let mut modules=[0isize;6];for side in load_order{let v:Vec<_>=args[side+1].encode_utf16().chain(Some(0)).collect();modules[side]=unsafe{LoadLibraryW(v.as_ptr())};assert_ne!(modules[side],0);}
    let kernels=modules.map(|m|{let p=unsafe{GetProcAddress(m,c"csv_scan".as_ptr().cast())};assert!(!p.is_null());unsafe{mem::transmute::<*mut (),Kernel>(p)}});
    for i in [0,2,4]{assert_eq!(modules[i],modules[i+1]);assert_eq!(kernels[i] as usize,kernels[i+1] as usize);}
    for i in 0..3{for j in 0..i{assert_ne!(modules[2*i],modules[2*j]);}}
    let mut output=vec![0i32;cases.iter().map(|c|if testing{128}else{c.calls}).max().unwrap()+8];
    for c in &cases {let calls=if testing{128}else{c.calls};for kernel in kernels{for _ in 0..warmups{
        let data=&mut output[..calls+8];data.fill(0x5A5A5A5A);data[4..calls+4].fill(c.expected^i32::MIN);
        unsafe{batch(kernel,c,&mut data[4..calls+4])};check(data,c);
    }}}
    let entries=modules.iter().enumerate().map(|(i,&m)|format!("{{\"Base\":{},\"Path\":{},\"Export\":{}}}",m,js(&path(m)),kernels[i] as usize)).collect::<Vec<_>>().join(",");
    let host=unsafe{GetModuleHandleW(ptr::null())};let start=clock();
    let meta=format!(concat!("{{\"Carrier\":\"Native\",\"Index\":{},\"Testing\":{},\"PID\":{},\"TID\":{},\"Creation\":{},\"Frequency\":{},\"Start\":{},",
        "\"Affinity\":4,\"PreviousAffinity\":{},\"Warmups\":{},\"Samples\":{},\"LoadOrder\":{:?},\"Clr\":{:?},\"Host\":{},\"HostBase\":{},\"Loop\":{},\"Output\":{},\"Modules\":[{}],\"Execution\":{{\"Profile\":{},\"Original\":{},\"Applied\":{}}}}}"),
        index,testing,guard.original.pid,guard.original.tid,guard.original.process_times[0],execution::frequency().unwrap(),start,previous,warmups,samples,load_order,clr(),js(&path(host)),host,
        batch as *const () as usize,output.as_ptr() as usize,entries,js(&args[11]),guard.original.json(),guard.applied.json());
    let mut file=BufWriter::new(fs::OpenOptions::new().create_new(true).write(true).open(&args[10]).unwrap());
    file.write_all(b"CSVID290").unwrap();file.write_all(&(meta.len() as u32).to_le_bytes()).unwrap();file.write_all(meta.as_bytes()).unwrap();
    let mut state=0x2900AA10u32+index;let mut rows=0u32;
    for pair in 0..samples/2 {for ci in shuffled(32,&mut state){let order=orders(index,ci)[pair];for mirror in 0..2{
        let mut sides=order;if mirror==1{sides.reverse();}for side in sides{
            let c=&cases[ci];let calls=if testing{128}else{c.calls};let data=&mut output[..calls+8];data.fill(0x5A5A5A5A);data[4..calls+4].fill(c.expected^i32::MIN);
            let before=observed();let begin=clock();unsafe{batch(kernels[side],c,&mut data[4..calls+4])};let end=clock();let after=observed();
            let thread_cpu=(after.thread_times[2]-before.thread_times[2])+(after.thread_times[3]-before.thread_times[3]);
            let process_cpu=(after.process_times[2]-before.process_times[2])+(after.process_times[3]-before.process_times[3]);check(data,c);
            for v in [ci as i32,(pair*2+mirror) as i32,side as i32,calls as i32]{file.write_all(&v.to_le_bytes()).unwrap();}
            for v in [begin,end,thread_cpu as i64,process_cpu as i64]{file.write_all(&v.to_le_bytes()).unwrap();}
            for v in [before.processor[1] as u32,after.processor[1] as u32]{file.write_all(&v.to_le_bytes()).unwrap();}
            let mut runs=Vec::<(i32,u32)>::new();for &v in &data[4..calls+4]{if let Some(t)=runs.last_mut(){if t.0==v{t.1+=1;continue;}}runs.push((v,1));}
            file.write_all(&(runs.len() as u32).to_le_bytes()).unwrap();for (v,n) in runs{file.write_all(&v.to_le_bytes()).unwrap();file.write_all(&n.to_le_bytes()).unwrap();}
            for &v in data[..4].iter().chain(&data[calls+4..]){file.write_all(&v.to_le_bytes()).unwrap();}observation(&mut file,&before);observation(&mut file,&after);rows+=1;
        }
    }}}
    assert!(cases==inputs(&args[7]));assert_eq!(clr(),[0;3]);for m in modules{assert_ne!(unsafe{FreeLibrary(m)},0);}
    let restored=guard.finish().unwrap();file.write_all(b"ENDID290").unwrap();file.write_all(&rows.to_le_bytes()).unwrap();
    file.write_all(&clock().to_le_bytes()).unwrap();file.write_all(&(previous as u64).to_le_bytes()).unwrap();observation(&mut file,&restored);file.flush().unwrap();
}

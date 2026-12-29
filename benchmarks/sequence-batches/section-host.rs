use std::{env,fs,io::{Read,Write,BufWriter},mem,ptr};
#[path="../fastenshtein/execution-observer/execution.rs"]
#[allow(dead_code)] // Shared module also exposes standalone-control APIs.
mod execution;
type Scalar=unsafe extern "C" fn(i32,i32)->i32;
type Batch=unsafe extern "C" fn(i32,i32,*mut i32,i32);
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
fn orders(index:u32,case:usize)->[[usize;10];10] {
    let basis: [[usize;10];10]=std::array::from_fn(|r| [0,1,9,2,8,3,7,4,6,5].map(|v|(v+r)%10));
    let mut state=(0x2710AA10+index*36+case as u32)^0x9E3779B9;
    let labels=shuffled(10,&mut state);let pairs=shuffled(10,&mut state);
    std::array::from_fn(|i|{state=state.wrapping_mul(1664525).wrapping_add(1013904223);let mut v=basis[pairs[i]].map(|r|labels[r]);if state>>31!=0{v.reverse();}v})
}
#[derive(PartialEq,Eq)]
struct Input{export:usize,length:i32,seed:i32,calls:usize,expected:i32}
fn integer(r:&mut impl Read)->i32 {let mut v=[0;4];r.read_exact(&mut v).unwrap();i32::from_le_bytes(v)}
fn inputs(file:&str)->Vec<Input> {
    let data=fs::read(file).unwrap();let mut r=&data[..];assert_eq!(integer(&mut r),36);
    let rows=(0..36).map(|_|{
        let export=usize::try_from(integer(&mut r)).unwrap();let length=integer(&mut r);let seed=integer(&mut r);assert_eq!(integer(&mut r),0);
        let calls=usize::try_from(integer(&mut r)).unwrap();let expected=integer(&mut r);
        assert!(export<6&&length>=0&&calls>0&&(calls+8)*4<=64*1024*1024);Input{export,length,seed,calls,expected}
    }).collect();assert!(r.is_empty());rows
}
#[inline(never)]
unsafe fn scalar_loop(s:Scalar,_b:Batch,c:&Input,values:&mut [i32]) {for value in values{*value=unsafe{s(c.length,c.seed)};}}
#[inline(never)]
unsafe fn batch_loop(_s:Scalar,b:Batch,c:&Input,values:&mut [i32]) {unsafe{b(c.length,c.seed,values.as_mut_ptr(),values.len() as i32)};}
type Runner=unsafe fn(Scalar,Batch,&Input,&mut [i32]);
fn check(data:&[i32],c:&Input) {
    assert!(data[..4].iter().chain(&data[data.len()-4..]).all(|&v|v==0x5A5A5A5A));
    assert!(data[4..data.len()-4].iter().all(|&v|v==c.expected),"Every logical result must match");
}
fn main() {
    assert!(cfg!(target_os="windows")&&cfg!(target_arch="x86_64")&&cfg!(target_endian="little"));assert_eq!(clr(),[0;3]);
    let args:Vec<_>=env::args().collect();assert_eq!(args.len(),16);let cases=inputs(&args[11]);
    for i in [1,3,5,7,9]{assert_eq!(args[i],args[i+1],"A/A must use the same path");}
    let index:u32=args[12].parse().unwrap();assert!(index<7);let testing=args[13]=="check";assert!(testing||args[13]=="time");
    let profile=execution::profile(&args[15]).unwrap();let guard=execution::Guard::enter(profile,true).unwrap();
    let previous=guard.original.settings.affinity.mask;
    let observed=||{let value=execution::snapshot().unwrap();assert!(execution::active(&value,profile));assert_eq!(value.settings,guard.applied.settings);value};
    let warmups=if testing{0}else{2};let samples=if testing{2}else{20};
    let load_orders:[[usize;10];7]=std::array::from_fn(|i|std::array::from_fn(|j|(i+j)%10));
    let mut modules=[0isize;10];for side in load_orders[index as usize]{let v:Vec<_>=args[side+1].encode_utf16().chain(Some(0)).collect();modules[side]=unsafe{LoadLibraryW(v.as_ptr())};assert_ne!(modules[side],0);}
    let names=["forward","reverse","countdown","span_reverse","span_countdown","control"];
    let scalars=modules.map(|m|names.map(|n|{let mut v=n.as_bytes().to_vec();v.push(0);let p=unsafe{GetProcAddress(m,v.as_ptr())};assert!(!p.is_null());unsafe{mem::transmute::<*mut (),Scalar>(p)}}));
    let batches=modules.map(|m|names.map(|n|{let v=format!("{n}_batch\0");let p=unsafe{GetProcAddress(m,v.as_ptr())};assert!(!p.is_null());unsafe{mem::transmute::<*mut (),Batch>(p)}}));
    for i in [0,2,4,6,8]{
        assert_eq!(modules[i],modules[i+1]);assert_eq!(scalars[i].map(|p|p as usize),scalars[i+1].map(|p|p as usize));assert_eq!(batches[i].map(|p|p as usize),batches[i+1].map(|p|p as usize));
    }
    for i in 0..5{for j in 0..i{assert_ne!(modules[2*i],modules[2*j]);}}
    let mut output=vec![0i32;cases.iter().map(|c|if testing{128}else{c.calls}).max().unwrap()+8];
    for c in &cases {let calls=if testing{128}else{c.calls};for mode in 0..2{for side in 0..10{for _ in 0..warmups{
        let data=&mut output[..calls+8];data.fill(0x5A5A5A5A);data[4..calls+4].fill(c.expected^i32::MIN);
        let run:Runner=if mode==0{scalar_loop}else{batch_loop};unsafe{run(scalars[side][c.export],batches[side][c.export],c,&mut data[4..calls+4])};check(data,c);
    }}}}
    let frequency=execution::frequency().unwrap();
    let entries=modules.iter().enumerate().map(|(i,&m)|format!("{{\"Base\":{},\"Path\":{},\"Scalars\":{:?},\"Batches\":{:?}}}",m,js(&path(m)),scalars[i].map(|p|p as usize),batches[i].map(|p|p as usize))).collect::<Vec<_>>().join(",");
    let host=unsafe{GetModuleHandleW(ptr::null())};let start=clock();
    let meta=format!(concat!("{{\"Carrier\":\"Native\",\"Index\":{},\"Testing\":{},\"PID\":{},\"TID\":{},\"Creation\":{},\"Frequency\":{},\"Start\":{},",
        "\"Affinity\":4,\"PreviousAffinity\":{},\"Warmups\":{},\"Samples\":{},\"LoadOrder\":{:?},\"Clr\":{:?},\"Host\":{},\"HostBase\":{},\"Loops\":{:?},\"Output\":{},\"Modules\":[{}],\"Execution\":{{\"Profile\":{},\"Original\":{},\"Applied\":{}}}}}"),
        index,testing,guard.original.pid,guard.original.tid,guard.original.process_times[0],frequency,start,previous,warmups,samples,load_orders[index as usize],clr(),js(&path(host)),host,
        [scalar_loop as *const () as usize,batch_loop as *const () as usize],output.as_ptr() as usize,entries,js(&args[15]),guard.original.json(),guard.applied.json());
    let mut file=BufWriter::new(fs::OpenOptions::new().create_new(true).write(true).open(&args[14]).unwrap());
    file.write_all(b"SCANB279").unwrap();file.write_all(&(meta.len() as u32).to_le_bytes()).unwrap();file.write_all(meta.as_bytes()).unwrap();
    let mut state=0x2710AA10u32+index;let mut rows=0u32;
    for pair in 0..samples/2 {for ci in shuffled(36,&mut state){let order=orders(index,ci)[pair];for mirror in 0..2{
        let modes=if (ci+pair+index as usize+mirror)%2==0{[0,1]}else{[1,0]};let mut sides=order;if mirror==1{sides.reverse();}
        for mode in modes{for side in sides{
            let c=&cases[ci];let calls=if testing{128}else{c.calls};let data=&mut output[..calls+8];data.fill(0x5A5A5A5A);data[4..calls+4].fill(c.expected^i32::MIN);
            let run:Runner=if mode==0{scalar_loop}else{batch_loop};let before=observed();let begin=clock();
            unsafe{run(scalars[side][c.export],batches[side][c.export],c,&mut data[4..calls+4])};
            let end=clock();let after=observed();
            let thread_cpu=(after.thread_times[2]-before.thread_times[2])+(after.thread_times[3]-before.thread_times[3]);
            let process_cpu=(after.process_times[2]-before.process_times[2])+(after.process_times[3]-before.process_times[3]);check(data,c);
            for v in [ci as i32,(pair*2+mirror) as i32,mode as i32,side as i32,calls as i32]{file.write_all(&v.to_le_bytes()).unwrap();}
            for v in [begin,end,thread_cpu as i64,process_cpu as i64]{file.write_all(&v.to_le_bytes()).unwrap();}
            for v in [before.processor[1] as u32,after.processor[1] as u32]{file.write_all(&v.to_le_bytes()).unwrap();}
            // Serialize the actual observed stream, not the expected value.
            let mut runs=Vec::<(i32,u32)>::new();for &v in &data[4..calls+4]{if let Some(t)=runs.last_mut(){if t.0==v{t.1+=1;continue;}}runs.push((v,1));}
            file.write_all(&(runs.len() as u32).to_le_bytes()).unwrap();for (v,n) in runs{file.write_all(&v.to_le_bytes()).unwrap();file.write_all(&n.to_le_bytes()).unwrap();}
            for &v in data[..4].iter().chain(&data[calls+4..]){file.write_all(&v.to_le_bytes()).unwrap();}observation(&mut file,&before);observation(&mut file,&after);rows+=1;
        }}
    }}}
    assert!(cases==inputs(&args[11]));assert_eq!(clr(),[0;3]);for m in modules{assert_ne!(unsafe{FreeLibrary(m)},0);}
    let restored=guard.finish().unwrap();
    file.write_all(b"ENDSB279").unwrap();file.write_all(&rows.to_le_bytes()).unwrap();file.write_all(&clock().to_le_bytes()).unwrap();file.write_all(&(previous as u64).to_le_bytes()).unwrap();observation(&mut file,&restored);file.flush().unwrap();
}

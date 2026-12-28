use std::{env,fs,hint::black_box,mem,time::Instant};

type Search=unsafe extern "C" fn(*const u8,i32,i32)->i32;
#[link(name="kernel32")]
unsafe extern "system" {
    fn LoadLibraryW(path:*const u16)->isize;
    fn GetProcAddress(module:isize,name:*const u8)->*mut ();
    fn FreeLibrary(module:isize)->i32;
    fn GetModuleHandleW(name:*const u16)->isize;
    fn GetCurrentProcessId()->u32;
}
fn load(path:&str)->isize {
    let name:Vec<_>=path.encode_utf16().chain(Some(0)).collect();
    let module=unsafe{LoadLibraryW(name.as_ptr())};assert_ne!(module,0);module
}
fn symbol(module:isize,name:&str)->Search {
    let name=std::ffi::CString::new(name).unwrap();
    let p=unsafe{GetProcAddress(module,name.as_ptr().cast())};assert!(!p.is_null());
    unsafe{mem::transmute::<*mut (),Search>(p)}
}
fn clr_absent() {
    for name in ["coreclr.dll","clr.dll","mscoree.dll"] {
        let name:Vec<_>=name.encode_utf16().chain(Some(0)).collect();
        assert_eq!(unsafe{GetModuleHandleW(name.as_ptr())},0);
    }
}
fn run(f:Search,data:*const u8,n:i32,value:i32,expected:i32,calls:usize)->u128 {
    let clock=Instant::now();
    for _ in 0..calls {
        assert_eq!(black_box(unsafe{f(black_box(data),black_box(n),black_box(value))}),expected);
    }
    clock.elapsed().as_nanos()
}
fn main() {
    let args:Vec<_>=env::args().collect();assert_eq!(args.len(),7);assert_eq!(args[5],"index-of-v1");
    let process:usize=args[3].parse().unwrap();assert!(process<7);
    let paths=[&args[1],&args[2],&args[6]];
    let mut modules=[0isize;3];let mut load_order=vec![];
    for step in 0..3 {
        let index=(step+process)%3;modules[index]=load(paths[index]);load_order.push(index);
    }
    clr_absent();
    let mut out=format!("{{\"protocol\":\"index-of-v1\",\"pid\":{},\"process\":{},\"clr_absent\":true,\"load_order\":{:?},\"rows\":[",
        unsafe{GetCurrentProcessId()},process,load_order);
    let mut first_row=true;
    for (width,name) in [(2,"chars"),(1,"bytes")] {
        let functions=modules.map(|module|symbol(module,name));
        for length in [0usize,1,7,8,9,15,16,17,31,32,33,64,257,4096,262144] {
            for shape in ["miss","first","middle","last","both"] {
                let mut storage=vec![0x8181u16;length+17];
                let data=unsafe{storage.as_mut_ptr().cast::<u8>().add(width)};
                let value=if width==2 {0xd800}else{255};
                let write=|at:usize|unsafe{
                    if width==2 {data.add(at*width).cast::<u16>().write_unaligned(value as u16);}
                    else {data.add(at).write(value as u8);}
                };
                let expected=if length==0||shape=="miss" {-1}else {
                    let i=match shape {"first"|"both"=>0,"middle"=>length/2,_=>length-1};
                    write(i);if shape=="both" {write(length-1);}i as i32
                };
                let before=storage.clone();
                let scanned=if expected<0 {length}else{expected as usize+1};
                let calls=(524288/scanned.max(1)).clamp(32,4096);
                for &f in &functions {run(f,data,length as i32,value,expected,10);}
                let mut values=vec![];
                for sample in 0..12 {
                    let mut ns=[0u128;3];
                    for step in 0..3 {
                        let index=(step+process+sample)%3;
                        ns[index]=run(functions[index],data,length as i32,value,expected,calls);
                    }
                    values.push(format!("[{},{},{}]",ns[0],ns[1],ns[2]));
                }
                assert_eq!(before,storage);
                if !first_row {out.push(',');}first_row=false;
                out.push_str(&format!("{{\"width\":{width},\"length\":{length},\"shape\":\"{shape}\",\"expected\":{expected},\"calls\":{calls},\"samples_ns\":[{}]}}",values.join(",")));
            }
        }
    }
    clr_absent();out.push_str("]}");fs::write(&args[4],out).unwrap();
    for module in modules {assert_ne!(unsafe{FreeLibrary(module)},0);}
}

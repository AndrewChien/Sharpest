use std::{env,fs,hint::black_box,mem,time::Instant};

type Search=unsafe extern "C" fn(*const u8,i32,i32,i32)->i32;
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
fn run(f:Search,data:*const u8,n:i32,a:i32,b:i32,expected:i32,calls:usize)->u128 {
    let clock=Instant::now();
    for _ in 0..calls {assert_eq!(black_box(unsafe{f(black_box(data),black_box(n),black_box(a),black_box(b))}),expected);}
    clock.elapsed().as_nanos()
}
fn main() {
    let args:Vec<_>=env::args().collect();assert!(args.len()==6||args.len()==7);
    let process:usize=args[3].parse().unwrap();
    let paths=if args.len()==7 {vec![&args[1],&args[2],&args[6]]}else{vec![&args[1],&args[2]]};
    let mut modules=vec![0isize;paths.len()];let mut load_order=vec![];
    for step in 0..paths.len() {
        let index=if paths.len()==3 {(step+process)%3}else{step};
        modules[index]=load(paths[index]);load_order.push(index);
    }
    let sharp=modules[0];let rust=modules[1];let parent=if modules.len()==3 {Some(modules[2])}else{None};
    clr_absent();
    let mut out=format!("{{\"pid\":{},\"process\":{},\"clr_absent\":true,\"rows\":[",unsafe{GetCurrentProcessId()},process);
    out=out.replace("\"rows\":[",&format!("\"load_order\":{:?},\"rows\":[",load_order));
    let mut first_row=true;
    for (width,name,scalar) in [(2,"chars","scalar_chars"),(1,"bytes","scalar_bytes")] {
        let functions=if let Some(module)=parent {vec![symbol(sharp,name),symbol(rust,name),symbol(module,name)]}
            else {vec![symbol(sharp,name),symbol(rust,name),symbol(sharp,scalar),symbol(rust,scalar)]};
        for length in [0usize,1,7,8,9,15,16,17,31,32,33,64,257,4096,262144] {
            for shape in ["miss","first","middle","last","both","equal"] {
                let mut storage=vec![0x8181u16;length+17];
                let data=unsafe{storage.as_mut_ptr().cast::<u8>().add(width)};
                let (a,b)=if width==2 {(0xd800,if shape=="equal"{0xd800}else{0xffff})}
                    else {(0,if shape=="equal"{0}else{255})};
                let write=|at:usize,v:i32|unsafe{if width==2 {data.add(at*width).cast::<u16>().write_unaligned(v as u16);}else{data.add(at).write(v as u8);}};
                let expected=if length==0||shape=="miss"{-1}else{
                    let i=match shape {"first"=>0,"middle"=>length/2,_=>length-1};write(i,b);
                    if shape=="both" {write(0,a);0}else{i as i32}
                };
                let before=storage.clone();
                let scanned=if expected<0 {length}else{expected as usize+1};
                let calls=(524288/(scanned.max(1))).clamp(32,4096);
                for &f in &functions {run(f,data,length as i32,a,b,expected,10);}
                // Pair the candidate with Rust SSE2 and either the parent or scalar controls.
                let mut values=vec![];
                for sample in 0..12 {
                    let mut ns=vec![0u128;functions.len()];
                    for step in 0..functions.len() {
                        let index=(step+process+sample)%functions.len();
                        ns[index]=run(functions[index],data,length as i32,a,b,expected,calls);
                    }
                    values.push(format!("[{}]",ns.iter().map(|v|v.to_string()).collect::<Vec<_>>().join(",")));
                }
                assert_eq!(before,storage);
                if !first_row{out.push(',');}first_row=false;
                out.push_str(&format!("{{\"width\":{width},\"length\":{length},\"shape\":\"{shape}\",\"expected\":{expected},\"calls\":{calls},\"samples_ns\":[{}]}}",values.join(",")));
            }
        }
    }
    clr_absent();out.push_str("]}");fs::write(&args[4],out).unwrap();
    // Bind the invocation to the frozen protocol version.
    assert_eq!(args[5],if parent.is_some(){"index-of-any-v4"}else{"index-of-any-v2"});
    if let Some(module)=parent {assert_ne!(unsafe{FreeLibrary(module)},0);}
    assert_ne!(unsafe{FreeLibrary(sharp)},0);assert_ne!(unsafe{FreeLibrary(rust)},0);
}

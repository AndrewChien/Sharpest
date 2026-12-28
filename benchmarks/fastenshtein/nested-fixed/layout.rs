// Untimed native mapping and occupied-slot control. No performance clock calls.
use std::{env,fs,io::Write,mem,ptr};
#[link(name="kernel32")]
unsafe extern "system" {
    fn LoadLibraryW(path:*const u16)->isize;
    fn FreeLibrary(module:isize)->i32;
    fn GetProcAddress(module:isize,name:*const u8)->*mut ();
    fn GetModuleHandleW(name:*const u16)->isize;
    fn GetCurrentProcessId()->u32;
    fn VirtualAlloc(address:*mut (),size:usize,kind:u32,protection:u32)->*mut ();
    fn VirtualFree(address:*mut (),size:usize,kind:u32)->i32;
    fn GetLastError()->u32;
    fn SetErrorMode(mode:u32)->u32;
}
include!("mapping.rs");
fn number(data:&[u8],at:&mut usize)->i32{let n=i32::from_le_bytes(data[*at..*at+4].try_into().unwrap());*at+=4;n}
fn main(){
    let args:Vec<_>=env::args().collect();assert_eq!(args.len(),6);
    let process:usize=args[2].parse().unwrap();assert!(process<7);
    assert!(args[3]=="layout"||args[3]=="collision");
    unsafe{SetErrorMode(0x8001)};
    let names=["before","duplicate","reference","after","rust"];
    let path=|side:usize,slot:usize|fixed_path(&format!("{}/{}.dll",args[1],names[side]),slot);
    let mut records=Vec::new();
    if args[3]=="collision"{
        for slot in 0..5{
            let address=unsafe{VirtualAlloc(BASES[slot] as *mut (),0x1000000,0x2000,1)};assert_eq!(address as usize,BASES[slot]);
            for side in 0..5{
                let wide:Vec<_>=path(side,slot).encode_utf16().chain(Some(0)).collect();
                let module=unsafe{LoadLibraryW(wide.as_ptr())};let error=unsafe{GetLastError()};assert_eq!(module,0);assert_ne!(error,0);
                assert_eq!(unsafe{GetModuleHandleW(wide.as_ptr())},0);
                records.push(format!("{{\"slot\":{slot},\"side\":{side},\"handle\":0,\"error\":{error}}}"));
            }
            assert_ne!(unsafe{VirtualFree(address,0,0x8000)},0);
        }
    }else{
        let data=fs::read(&args[4]).unwrap();let mut at=0;assert_eq!(number(&data,&mut at),46);let mut cases=Vec::new();
        for _ in 0..46{
            let mut values=Vec::new();for _ in 0..2{let n=usize::try_from(number(&data,&mut at)).unwrap();let v=(0..n).map(|_|{let v=u16::from_le_bytes(data[at..at+2].try_into().unwrap());at+=2;v}).collect::<Vec<_>>();values.push(v);}
            let calls=number(&data,&mut at);assert!(calls>0);let expected=number(&data,&mut at);cases.push((values,expected));
        }assert_eq!(at,data.len());
        type Kernel=unsafe extern "C" fn(*const u16,i32,*const u16,i32)->i32;
        for epoch in 0..5{
            let order=load_order(process,epoch);let mut modules=[0isize;5];
            for (slot,side) in order.into_iter().enumerate(){modules[side]=load_fixed(&path(side,slot),slot);}
            for side in 0..5{
                let slot=order.iter().position(|&s|s==side).unwrap();let address=unsafe{GetProcAddress(modules[side],c"distance".as_ptr().cast())};assert!(!address.is_null());let f:Kernel=unsafe{mem::transmute(address)};
                for (v,expected) in &cases{let a=if v[0].is_empty(){ptr::null()}else{v[0].as_ptr()};let b=if v[1].is_empty(){ptr::null()}else{v[1].as_ptr()};assert_eq!(unsafe{f(a,v[0].len() as i32,b,v[1].len() as i32)},*expected);}
                records.push(format!("{{\"epoch\":{epoch},\"slot\":{slot},\"side\":{side},\"base\":{},\"export\":{},\"values\":46}}",modules[side],address as usize));
            }
            for side in order.into_iter().rev(){assert_ne!(unsafe{FreeLibrary(modules[side])},0);}
            for side in 0..5{let slot=order.iter().position(|&s|s==side).unwrap();let wide:Vec<_>=path(side,slot).encode_utf16().chain(Some(0)).collect();assert_eq!(unsafe{GetModuleHandleW(wide.as_ptr())},0);}
        }
    }
    let mut file=fs::OpenOptions::new().create_new(true).write(true).open(&args[5]).unwrap();
    write!(file,"{{\"pid\":{},\"process\":{process},\"mode\":\"{}\",\"unloaded\":true,\"records\":[{}]}}",unsafe{GetCurrentProcessId()},args[3],records.join(",")).unwrap();
}

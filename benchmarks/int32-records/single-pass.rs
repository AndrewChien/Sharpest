include!("main.rs");

/// Copy-out ABI: validate all descriptors, compute into locals, then store in
/// parameter order. Outputs may alias each other or the caller's input storage.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn summarize_once(data:*const u8,length:i32,sum:*mut i32,count:*mut i32,error:*mut i32)->i32 {
    if length<0 || data.is_null()&&length!=0 || [sum,count,error].iter().any(|p|p.is_null()||(*p as usize)%4!=0) {
        std::process::exit(70);
    }
    let result={
        let bytes=if length==0 {&[]} else {unsafe{slice::from_raw_parts(data,length as usize)}};
        summarize_bytes(bytes)
    };
    unsafe {sum.write(result.1);count.write(result.2);error.write(result.3);}
    result.0
}

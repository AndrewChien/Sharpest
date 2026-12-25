use std::ffi::c_void;

fn space(c: u16) -> bool { c == 32 || (9..=13).contains(&c) }

// Independent positive accumulation with checked u32 arithmetic.
fn parse(input: &[u16]) -> Option<i32> {
    let mut end=input.len();
    while end>0 && input[end-1]==0 { end-=1; }
    while end>0 && space(input[end-1]) { end-=1; }
    let mut start=0;
    while start<end && space(input[start]) { start+=1; }
    if start==end { return None; }
    let negative=input[start]==45;
    if negative || input[start]==43 { start+=1; }
    if start==end { return None; }
    let limit=if negative { 2147483648u32 } else { 2147483647u32 };
    let mut value=0u32;
    for &c in &input[start..end] {
        let digit=c.wrapping_sub(48);
        if digit>9 { return None; }
        value=value.checked_mul(10)?.checked_add(digit as u32)?;
        if value>limit { return None; }
    }
    Some(if negative { (0u32.wrapping_sub(value)) as i32 } else { value as i32 })
}

#[unsafe(no_mangle)]
pub unsafe extern "C" fn parse_utf16(data: *const u16,length: i32,output: *mut i32) -> i32 {
    if length<0 || (length>0 && data.is_null()) || (!data.is_null() && data.addr()%2!=0) || output.is_null() || output.addr()%4!=0 {
        std::process::abort();
    }
    let input=if length==0 { &[][..] } else { unsafe { std::slice::from_raw_parts(data,length as usize) } };
    let parsed=parse(input);
    // The exported out pointer may overlap input, so write only after all reads.
    unsafe { output.write(parsed.unwrap_or(0)); }
    parsed.is_some() as i32
}

#[link(name="kernel32")]
unsafe extern "system" {
    fn GetProcessHeap() -> *mut c_void;
    fn HeapAlloc(heap:*mut c_void,flags:u32,size:usize) -> *mut c_void;
    fn HeapFree(heap:*mut c_void,flags:u32,pointer:*mut c_void) -> i32;
}

#[unsafe(no_mangle)]
pub unsafe extern "C" fn buffer(length:i32,kind:i32) -> i32 {
    if length<0 { return -2; }
    if length==0 { return -1; }
    unsafe {
        let heap=GetProcessHeap();
        let memory=HeapAlloc(heap,0,length as usize*2) as *mut u16;
        if memory.is_null() { std::process::abort(); }
        let input=std::slice::from_raw_parts_mut(memory,length as usize);
        input.fill(48);
        match kind { 1=>input[length as usize-1]=55,2=>input[length as usize-1]=0xd800,3=>input[0]=45,_=>{} }
        let result=parse(input).unwrap_or(-1);
        if HeapFree(heap,0,memory.cast())==0 { std::process::abort(); }
        result
    }
}

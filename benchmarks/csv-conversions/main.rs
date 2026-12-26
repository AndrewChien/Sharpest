use std::ffi::c_void;

fn boolean(input: &[u16]) -> Option<bool> {
    for (token, value) in [(b"true".as_slice(), true), (b"false".as_slice(), false)] {
        if input.len() == token.len() && input.iter().zip(token).all(|(&c, &ascii)|
            c == ascii as u16 || c == ascii.to_ascii_uppercase() as u16) {
            return Some(value);
        }
    }
    None
}

fn integer(input: &[u16]) -> Option<i32> {
    let ascii_space = |c: u16| c == 32 || (9..=13).contains(&c);
    let mut end = input.len();
    while end > 0 && input[end - 1] == 0 { end -= 1; }
    while end > 0 && ascii_space(input[end - 1]) { end -= 1; }
    let mut start = 0;
    while start < end && ascii_space(input[start]) { start += 1; }
    if start == end { return None; }
    let negative = input[start] == 45;
    if negative || input[start] == 43 { start += 1; }
    if start == end { return None; }
    let limit = if negative { 2147483648u32 } else { 2147483647u32 };
    let mut value = 0u32;
    for &c in &input[start..end] {
        let digit = c.wrapping_sub(48);
        if digit > 9 { return None; }
        value = value.checked_mul(10)?.checked_add(digit as u32)?;
        if value > limit { return None; }
    }
    Some(if negative { (0u32.wrapping_sub(value)) as i32 } else { value as i32 })
}

fn parse(input: &[u16], mode: i32) -> (i32, i32) {
    if mode == 0 {
        return boolean(input).map_or((0, 0), |value| (1, value as i32));
    }
    if mode != 1 && mode != 2 { return (-1, 0); }
    if input.iter().all(|&c| char::from_u32(c as u32).is_some_and(char::is_whitespace)) {
        return (1, 0);
    }
    if mode == 1 {
        boolean(input).map_or((0, 0), |value| (2, value as i32))
    } else {
        integer(input).map_or((0, 0), |value| (2, value))
    }
}

#[unsafe(no_mangle)]
pub unsafe extern "C" fn convert(data: *const u16, length: i32, mode: i32, output: *mut i32) -> i32 {
    if length < 0 || (length > 0 && data.is_null()) || (!data.is_null() && data.addr() % 2 != 0) ||
        output.is_null() || output.addr() % 4 != 0 { std::process::abort(); }
    let (status, value) = {
        let input = if length == 0 { &[][..] } else { unsafe { std::slice::from_raw_parts(data, length as usize) } };
        parse(input, mode)
    };
    // Foreign output may overlap the input; all reads finish before the copy.
    unsafe { output.write(value); }
    status
}

#[link(name = "kernel32")]
unsafe extern "system" {
    fn GetProcessHeap() -> *mut c_void;
    fn HeapAlloc(heap: *mut c_void, flags: u32, size: usize) -> *mut c_void;
    fn HeapFree(heap: *mut c_void, flags: u32, pointer: *mut c_void) -> i32;
}

#[unsafe(no_mangle)]
pub unsafe extern "C" fn buffer(length: i32, mode: i32) -> i32 {
    if length < 0 { return -1; }
    if length == 0 { return parse(&[], mode).0; }
    unsafe {
        let heap = GetProcessHeap();
        let memory = HeapAlloc(heap, 0, length as usize * 2) as *mut u16;
        if memory.is_null() { std::process::abort(); }
        let input = std::slice::from_raw_parts_mut(memory, length as usize);
        input.fill(32);
        let status = parse(input, mode).0;
        if HeapFree(heap, 0, memory.cast()) == 0 { std::process::abort(); }
        status
    }
}

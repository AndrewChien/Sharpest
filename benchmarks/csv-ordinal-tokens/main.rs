use std::ffi::c_void;

#[repr(C)]
#[derive(Clone, Copy)]
struct Tokens<'a> { truth: &'a [u16], falsehood: &'a [u16] }

impl Tokens<'_> {
    fn convert(self, input: &[u16], mode: i32) -> (i32, i32) {
        if mode != 0 && mode != 1 { return (-1, 0); }
        if input.iter().all(|&c| char::from_u32(c as u32).is_some_and(char::is_whitespace)) {
            return (if mode == 0 { 0 } else { 1 }, 0);
        }
        let success = if input == self.truth { Some(true) }
            else if input == self.falsehood { Some(false) } else { None };
        success.map_or((0, 0), |value| (if mode == 0 { 1 } else { 2 }, value as i32))
    }
}

#[unsafe(no_mangle)]
pub unsafe extern "C" fn convert(data: *const u16, length: i32, truth: *const u16, truth_length: i32,
    falsehood: *const u16, false_length: i32, mode: i32, output: *mut i32) -> i32 {
    for (pointer, count) in [(data, length), (truth, truth_length), (falsehood, false_length)] {
        if count < 0 || (count > 0 && pointer.is_null()) || (!pointer.is_null() && pointer.addr() % 2 != 0) {
            std::process::abort();
        }
    }
    if output.is_null() || output.addr() % 4 != 0 { std::process::abort(); }
    unsafe fn view<'a>(pointer: *const u16, length: i32) -> &'a [u16] {
        if length == 0 { &[] } else { unsafe { std::slice::from_raw_parts(pointer, length as usize) } }
    }
    let (status, value) = unsafe {
        let tokens = Tokens { truth: view(truth, truth_length), falsehood: view(falsehood, false_length) };
        tokens.convert(view(data, length), mode)
    };
    // All reads finish before foreign output is written, including token aliases.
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
    let tokens = Tokens { truth: &[], falsehood: &[] };
    if length == 0 { return tokens.convert(&[], mode).0; }
    unsafe {
        let heap = GetProcessHeap();
        let memory = HeapAlloc(heap, 0, length as usize * 2) as *mut u16;
        if memory.is_null() { std::process::abort(); }
        let data = std::slice::from_raw_parts_mut(memory, length as usize);
        data.fill(32);
        let status = tokens.convert(data, mode).0;
        if HeapFree(heap, 0, memory.cast()) == 0 { std::process::abort(); }
        status
    }
}

#[unsafe(no_mangle)]
pub extern "C" fn metadata(selector: i32) -> i32 {
    match selector {
        0 => std::mem::size_of::<Tokens<'_>>() as i32,
        1 => std::mem::align_of::<Tokens<'_>>() as i32,
        2 => std::mem::offset_of!(Tokens<'_>, truth) as i32,
        3 => std::mem::offset_of!(Tokens<'_>, falsehood) as i32,
        _ => -1,
    }
}

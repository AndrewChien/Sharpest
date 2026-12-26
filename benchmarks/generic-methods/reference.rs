fn identity<T>(value: T) -> T { value }
#[inline(never)]
fn choose<T>(first: T, second: T, take_first: bool) -> T {
    if take_first { first } else { second }
}
fn first<T: Copy>(values: &[T]) -> T { values[0] }
fn swap<T>(left: &mut T, right: &mut T) { std::mem::swap(left, right); }

#[link(name = "kernel32")]
unsafe extern "system" { fn ExitProcess(code: u32) -> !; }
fn validate(data: *const u8, length: i32, alignment: usize) {
    if length < 0 || (data.is_null() && length != 0) || (data as usize & (alignment - 1)) != 0 {
        unsafe { ExitProcess(70) }
    }
}

#[unsafe(no_mangle)]
pub extern "C" fn keep(value: i32) -> i32 { identity(value) }
#[unsafe(no_mangle)]
pub extern "C" fn pick(a: i32, b: i32, selector: i32) -> i32 { choose(a, b, selector != 0) }
#[unsafe(no_mangle)]
pub extern "C" fn swapped(mut a: i32, mut b: i32) -> i32 {
    swap(&mut a, &mut b);
    a.wrapping_shl(16) ^ b
}
#[unsafe(no_mangle)]
pub unsafe extern "C" fn head_byte(data: *const u8, length: i32) -> i32 {
    validate(data, length, 1);
    if length == 0 { 0 } else { first(unsafe { std::slice::from_raw_parts(data, length as usize) }) as i32 }
}
#[unsafe(no_mangle)]
pub unsafe extern "C" fn head_char(data: *const u16, length: i32) -> i32 {
    validate(data.cast(), length, 2);
    if length == 0 { 0 } else { first(unsafe { std::slice::from_raw_parts(data, length as usize) }) as i32 }
}

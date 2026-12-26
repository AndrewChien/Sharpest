use std::slice;

#[inline(never)]
fn consume(value: Box<[u16]>, seed: i32) -> i32 {
    let mut sum = seed;
    for &unit in value.iter() { sum = sum.wrapping_add(i32::from(unit) ^ seed); }
    sum
}

/// Copy the complete UTF-16 input, consume every code unit, and release the owned result.
/// The caller supplies an accessible aligned region when length is positive.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn clone_scan(source: *const u16, length: i32, seed: i32) -> i32 {
    let input = if length == 0 { &[] } else { unsafe { slice::from_raw_parts(source, length as usize) } };
    consume(input.to_vec().into_boxed_slice(), seed)
}

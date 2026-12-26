use std::slice;

#[inline(never)]
fn consume(value: Box<[u16]>, seed: i32) -> i32 {
    value.iter().fold(seed, |sum, &unit| sum.wrapping_add(i32::from(unit) ^ seed))
}

#[unsafe(no_mangle)]
pub unsafe extern "C" fn clone_scan(source: *const u16, length: i32, seed: i32) -> i32 {
    let input = if length == 0 { &[] } else { unsafe { slice::from_raw_parts(source, length as usize) } };
    let mut destination = vec![0u16; input.len()];
    destination.copy_from_slice(input);
    consume(destination.into_boxed_slice(), seed)
}

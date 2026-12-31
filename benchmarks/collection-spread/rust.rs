#[unsafe(no_mangle)]
pub unsafe extern "C" fn copy(source: *const i32, length: i32, output: *mut i32, capacity: i32) -> i32 {
    assert!(length >= 0 && length <= i32::MAX - 2);
    assert!(capacity >= length + 2);
    let input = if length == 0 { &[] } else { unsafe { std::slice::from_raw_parts(source, length as usize) } };
    let mut values = Vec::with_capacity(input.len() + 2);
    values.push(1);
    values.extend_from_slice(input);
    values.push(9);
    unsafe { std::ptr::copy_nonoverlapping(values.as_ptr(), output, values.len()) };
    values.len() as i32
}

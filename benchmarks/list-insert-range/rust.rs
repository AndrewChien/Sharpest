#[unsafe(no_mangle)]
pub unsafe extern "C" fn insert(
    source: *const i32, length: i32, output: *mut i32, capacity: i32,
    initial_capacity: i32, index: i32,
) -> i32 {
    assert!(length >= 0 && length <= i32::MAX - 3);
    assert!(capacity >= length + 3 && initial_capacity >= 0);
    let input = if length == 0 { &[] } else { unsafe { std::slice::from_raw_parts(source, length as usize) } };
    let mut values = Vec::with_capacity(initial_capacity as usize);
    values.extend_from_slice(&[1, 2, 9]);
    let index = index as usize;
    let old_len = values.len();
    assert!(index <= old_len);
    if !input.is_empty() {
        values.reserve(input.len());
        // Reserve can relocate the allocation. The independent input slice does
        // not alias this Vec, while its old suffix may overlap its destination.
        unsafe {
            let data = values.as_mut_ptr();
            if index != old_len {
                std::ptr::copy(data.add(index), data.add(index + input.len()), old_len - index);
            }
            std::ptr::copy_nonoverlapping(input.as_ptr(), data.add(index), input.len());
            values.set_len(old_len + input.len());
        }
    }
    unsafe { std::ptr::copy_nonoverlapping(values.as_ptr(), output, values.len()) };
    values.len() as i32
}

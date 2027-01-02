// Each Sharpest view becomes a pointer followed by its signed 32-bit element count.
#[no_mangle]
pub unsafe extern "C" fn copy_add(source: *const i32, length: i32, destination: *mut i32, capacity: i32, delta: i32) -> i64 {
    if length < 0 || capacity < length { return -1; }
    let mut sum = 0i64;
    for index in 0..length as usize {
        let value = source.add(index).read();
        destination.add(index).write(value + delta);
        sum += value as i64;
    }
    sum
}

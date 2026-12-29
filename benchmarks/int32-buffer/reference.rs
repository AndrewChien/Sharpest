use std::{ptr, slice};

fn abort() -> ! { std::process::exit(70) }
fn range(data: usize, length: i32) -> (usize, usize) {
    if length < 0 || (length != 0 && data == 0) || data % 4 != 0 { abort(); }
    let bytes = (length as usize).checked_mul(4).unwrap_or_else(|| abort());
    (data, data.checked_add(bytes).unwrap_or_else(|| abort()))
}

#[unsafe(no_mangle)]
pub unsafe extern "C" fn transform(source: *const i32, length: i32,
    destination: *mut i32, capacity: i32, seed: i32,
    written: *mut i32, checksum: *mut i32) -> i32 {
    let (a, ae) = range(source as usize, length);
    let (b, be) = range(destination as usize, capacity);
    if written.is_null() || checksum.is_null() || (written as usize) % 4 != 0 || (checksum as usize) % 4 != 0 { abort(); }
    if length != 0 && capacity != 0 && a < be && b < ae { abort(); }
    let (status, count, sum) = {
        // Empty descriptors never construct slices from null. All borrows end before copyout.
        let input = if length == 0 { &[] } else { unsafe { slice::from_raw_parts(source, length as usize) } };
        let output = if capacity == 0 { &mut [] } else { unsafe { slice::from_raw_parts_mut(destination, capacity as usize) } };
        if output.len() < input.len() { (0, 0, seed) }
        else {
            let mut sum = seed;
            for (i, &value) in input.iter().enumerate() {
                let value = value.wrapping_mul(33).wrapping_add(seed).wrapping_add(i as i32);
                output[i] = value;
                sum = sum.wrapping_add(value);
            }
            (1, length, sum)
        }
    };
    unsafe { ptr::write(written, count); ptr::write(checksum, sum); }
    status
}

// Independent allocator-import control, excluded from transform observations.
#[unsafe(no_mangle)]
pub extern "C" fn heap_control(count: i32, seed: i32) -> i32 {
    if count < 0 { abort(); }
    let mut values = vec![0i32; count as usize];
    if values.is_empty() { return 0; }
    values[0] = seed;
    std::hint::black_box(&values);
    values[values.len()-1]
}

fn select<'a>(a: &'a [i32], b: &'a [i32], c: &'a [i32], key: i32) -> &'a [i32] {
    match key {
        ..0 => a,
        0 => b,
        _ => c,
    }
}

#[unsafe(no_mangle)]
pub extern "C" fn read(key: i32, index: i32) -> i32 {
    let a: &[i32] = &[3, 5, 7, 9];
    let b: &[i32] = &[11, 13, 17, 19];
    let c: &[i32] = &[23, 29, 31, 37];
    let selected = select(a, b, c, key);
    if index < 0 || index >= 4 { return -1; }
    selected[index as usize]
}

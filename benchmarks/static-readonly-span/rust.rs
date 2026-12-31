#[unsafe(no_mangle)]
pub extern "C" fn read(index: i32) -> i32 {
    let data: &'static [i32] = &[1, 3, 4, 9];
    data[index as usize]
}

#[unsafe(no_mangle)]
pub extern "C" fn fold(mut value: i32, rounds: i32) -> i32 {
    fn keep<T>(input: T) -> T { input }
    for _ in 0..rounds { value = keep(value.wrapping_mul(17).wrapping_add(3)); }
    value
}

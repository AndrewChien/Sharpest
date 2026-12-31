#[unsafe(no_mangle)]
pub extern "C" fn fold(mut value: i32, rounds: i32) -> i32 {
    fn mix(input: i32) -> i32 { input.wrapping_mul(17).wrapping_add(3) }
    for _ in 0..rounds { value = mix(value); }
    value
}

struct Slot<T> { value: T }
impl<T> Slot<T> {
    #[inline(never)]
    fn replace(&mut self, next: T) -> T { std::mem::replace(&mut self.value, next) }
}
#[inline(never)]
fn step(state: i32, a: i32, b: i32) -> i32 { state.wrapping_mul(31) ^ a ^ b }
#[inline(never)]
fn finish(a: &[i32], b: &[i32], mut state: i32) -> i32 {
    for &v in a.iter().chain(b) { state = state.wrapping_mul(17) ^ v; }
    state
}
fn first(seed: i32) -> Box<[i32]> { let mut a = vec![0; 1].into_boxed_slice(); a[0] = seed; a }
fn second(seed: i32) -> Box<[i32]> {
    let mut a = vec![0; 3].into_boxed_slice(); a[0] = seed.wrapping_mul(17).wrapping_add(3); a[1] = 7; a[2] = 11; a
}
fn first_list(seed: i32) -> Vec<i32> { let mut a = Vec::with_capacity(1); a.push(seed); a }
fn second_list(seed: i32) -> Vec<i32> {
    let mut a = Vec::with_capacity(3); a.push(seed.wrapping_mul(17).wrapping_add(3)); a.push(7); a.push(11); a
}
#[unsafe(no_mangle)]
pub extern "C" fn array_swap(rounds: i32, seed: i32) -> i32 {
    let mut slot = Slot { value: first(seed) }; let mut other = second(seed); let mut state = seed;
    for _ in 0..rounds { other = slot.replace(other); state = state.wrapping_mul(31) ^ slot.value.len() as i32 ^ other.len() as i32; }
    finish(&slot.value, &other, state)
}
#[unsafe(no_mangle)]
pub extern "C" fn list_swap(rounds: i32, seed: i32) -> i32 {
    let mut slot = Slot { value: first_list(seed) }; let mut other = second_list(seed); let mut state = seed;
    for _ in 0..rounds { other = slot.replace(other); state = state.wrapping_mul(31) ^ slot.value.len() as i32 ^ other.len() as i32; }
    finish(&slot.value, &other, state)
}
#[unsafe(no_mangle)]
pub extern "C" fn array_control(rounds: i32, seed: i32) -> i32 {
    let a = first(seed); let b = second(seed); let mut state = seed;
    for _ in 0..rounds { state = step(state, a.len() as i32, b.len() as i32); }
    if rounds > 0 && rounds & 1 != 0 { finish(&b, &a, state) } else { finish(&a, &b, state) }
}
#[unsafe(no_mangle)]
pub extern "C" fn list_control(rounds: i32, seed: i32) -> i32 {
    let a = first_list(seed); let b = second_list(seed); let mut state = seed;
    for _ in 0..rounds { state = step(state, a.len() as i32, b.len() as i32); }
    if rounds > 0 && rounds & 1 != 0 { finish(&b, &a, state) } else { finish(&a, &b, state) }
}

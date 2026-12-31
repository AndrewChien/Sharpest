#[inline(never)]
fn first(input: &[i32]) -> &[i32] { &input[..1] }

#[inline(never)]
fn tail(input: &[i32]) -> &[i32] { &input[1..] }

#[inline(never)]
fn apply(callback: fn(&[i32]) -> &[i32], input: &[i32]) -> &[i32] { callback(input) }

#[unsafe(no_mangle)]
pub extern "C" fn callback_select(selector: i32, index: i32) -> i32 {
    let input: &[i32] = &[3, 7, 11, 13];
    let callback: fn(&[i32]) -> &[i32] = if selector == 0 { first } else { tail };
    let selected = apply(callback, input);
    if index < 0 || index as usize >= selected.len() { return -1; }
    selected[index as usize]
}

#[inline(never)]
fn plus(value: i32) -> i32 { value.wrapping_add(3) }

#[inline(never)]
fn double(value: i32) -> i32 { value.wrapping_mul(2) }

#[inline(never)]
fn apply(transform: fn(i32) -> i32, value: i32) -> i32 { transform(value) }

#[unsafe(no_mangle)]
pub extern "C" fn callback_select(selector: i32, value: i32) -> i32 {
    let transform: fn(i32) -> i32 = if selector == 0 { plus } else { double };
    apply(transform, value)
}

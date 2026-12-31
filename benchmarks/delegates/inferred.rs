#[inline(never)]
fn keep<T>(value: T) -> T { value }

#[inline(never)]
fn zero<T: Default>(_: T) -> T { T::default() }

#[inline(never)]
fn apply<T>(transform: fn(T) -> T, value: T) -> T { transform(value) }

#[unsafe(no_mangle)]
pub extern "C" fn callback_select(selector: i32, value: i32) -> i32 {
    let transform: fn(i32) -> i32 = if selector == 0 { keep } else { zero };
    apply(transform, value)
}

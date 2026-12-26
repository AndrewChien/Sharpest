#![allow(dead_code)]

#[derive(Clone, Copy, Default)]
struct Empty;
#[derive(Clone, Copy, Default)]
struct Unit;
#[derive(Clone, Copy, Default)]
#[repr(C)]
struct Nested { first: Empty, second: Unit }
#[repr(C)]
struct Mixed { first: Empty, value: i32, last: Nested }

fn make(checksum: &mut i32, index: i32) -> Nested {
    *checksum = checksum.wrapping_mul(31).wrapping_add(index);
    Nested::default()
}

#[unsafe(no_mangle)]
pub extern "C" fn run(count: i32, seed: i32) -> i32 {
    assert!(count >= 0);
    let array = vec![Empty; count as usize];
    let mut list = Vec::with_capacity(count as usize);
    let mut checksum = seed;
    for i in 0..count { list.push(make(&mut checksum, i)); }
    for _value in list { checksum = checksum.wrapping_mul(17).wrapping_add(1); }
    checksum.wrapping_add(array.len() as i32)
}

#[unsafe(no_mangle)]
pub extern "C" fn grow(count: i32, seed: i32) -> i32 {
    assert!(count >= 0);
    let mut list = Vec::new();
    let mut checksum = seed;
    for i in 0..count { list.push(make(&mut checksum, i)); }
    let array = list.into_boxed_slice();
    for _value in &array { checksum = checksum.wrapping_mul(17).wrapping_add(1); }
    checksum.wrapping_add(array.len() as i32)
}

#[unsafe(no_mangle)]
pub extern "C" fn buffer(count: i32, seed: i32) -> i32 {
    assert!(count >= 0);
    let mut array = vec![0u8; count as usize];
    for i in 0..count { array[i as usize] = seed.wrapping_add(i) as u8; }
    sum(&array, seed)
}

#[inline(never)]
fn sum(array: &[u8], seed: i32) -> i32 {
    let mut checksum = seed;
    for &value in array { checksum = checksum.wrapping_mul(17).wrapping_add(value as i32); }
    checksum
}

#[cfg(layout_probe)]
fn main() {
    fn layout<T>(name: &str) { println!("{name} size={} align={}", size_of::<T>(), align_of::<T>()); }
    layout::<Empty>("Empty"); layout::<Unit>("Unit"); layout::<Nested>("Nested"); layout::<Mixed>("Mixed");
    println!("Mixed offsets={}/{}/{}", std::mem::offset_of!(Mixed, first), std::mem::offset_of!(Mixed, value), std::mem::offset_of!(Mixed, last));
    layout::<Option<Empty>>("Option<Empty>"); layout::<Option<Option<Empty>>>("Option<Option<Empty>>");
    layout::<Result<Empty,Nested>>("Result<Empty,Nested>");
    layout::<Option<Result<Empty,Nested>>>("Option<Result<Empty,Nested>>");
    layout::<Result<Empty,bool>>("Result<Empty,bool>"); layout::<Result<bool,Empty>>("Result<bool,Empty>");
    layout::<Result<Empty,i32>>("Result<Empty,int>"); layout::<Result<i32,Empty>>("Result<int,Empty>");
}

#[cfg(layout_probe)]
use std::mem::{size_of, align_of};
#[cfg(layout_probe)]
#[repr(C)]
struct ByteTriple { a: u8, b: u8, c: u8 }
#[cfg(layout_probe)]
#[repr(C)]
struct Mixed { a: u8, number: i32, b: u8 }

#[unsafe(no_mangle)]
pub extern "C" fn checksum(count: i32, seed: i32) -> i32 {
    if count < 0 { return -1; }
    let mut values = vec![0u8; count as usize].into_boxed_slice();
    for i in 0..count {
        values[i as usize] = (seed.wrapping_add(i.wrapping_mul(17)) & 255) as u8;
    }
    let mut sum = 0i32;
    for &value in values.iter() { sum = (sum + value as i32) & 65535; }
    sum
}

#[unsafe(no_mangle)]
pub extern "C" fn parse(count: i32, seed: i32) -> i32 {
    if count < 0 { return -1; }
    let mut values = vec![0u8; count as usize].into_boxed_slice();
    for i in 0..count {
        values[i as usize] = if i & 7 == 7 { 44 } else { (48 + (i.wrapping_add(seed) & 7)) as u8 };
    }
    let mut number = 0i32;
    let mut sum = 0i32;
    for &value in values.iter() {
        if value >= 48 && value <= 57 { number = (number * 10 + value as i32 - 48) & 65535; }
        else { sum = (sum + number) & 65535; number = 0; }
    }
    (sum + number) & 65535
}

#[cfg(layout_probe)]
fn main() {
    println!("u8: size={}, align={}", size_of::<u8>(), align_of::<u8>());
    println!("ByteTriple: size={}, align={}, offsets={},{},{}", size_of::<ByteTriple>(), align_of::<ByteTriple>(),
        std::mem::offset_of!(ByteTriple,a), std::mem::offset_of!(ByteTriple,b), std::mem::offset_of!(ByteTriple,c));
    println!("Mixed: size={}, align={}, offsets={},{},{}", size_of::<Mixed>(), align_of::<Mixed>(),
        std::mem::offset_of!(Mixed,a), std::mem::offset_of!(Mixed,number), std::mem::offset_of!(Mixed,b));
    println!("Option<u8>: size={}, align={}", size_of::<Option<u8>>(), align_of::<Option<u8>>());
    println!("Option<bool>: size={}, align={}", size_of::<Option<bool>>(), align_of::<Option<bool>>());
    println!("Box<[u8]>: size={}, align={}", size_of::<Box<[u8]>>(), align_of::<Box<[u8]>>());
}

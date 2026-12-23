fn read(a: &[i32]) -> i32 {
    a.iter().enumerate().fold(0_i32,|sum,(i,n)| sum.wrapping_add((i as i32+1).wrapping_mul(*n))&65535)
}
#[unsafe(no_mangle)]
pub extern "C" fn grow(count: i32,seed: i32) -> i32 {
    let mut a=Vec::new();
    for i in 0..count.max(0) { a.push(seed.wrapping_add(i.wrapping_mul(17))&65535); }
    read(&a)
}
#[unsafe(no_mangle)]
pub extern "C" fn shrink(count: i32,seed: i32) -> i32 {
    let count=count.max(0);
    let mut a=Vec::with_capacity((count*2+1) as usize);
    for i in 0..count { a.push(seed.wrapping_add(i.wrapping_mul(17))&65535); }
    read(&a.into_boxed_slice())
}
#[cfg(layout_probe)]
fn main() {
    println!("Vec<i32>: size={}, align={}; Box<[i32]>: size={}, align={}; element size={}",std::mem::size_of::<Vec<i32>>(),std::mem::align_of::<Vec<i32>>(),std::mem::size_of::<Box<[i32]>>(),std::mem::align_of::<Box<[i32]>>(),std::mem::size_of::<i32>());
}

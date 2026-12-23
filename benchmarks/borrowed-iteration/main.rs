#[repr(C)]
struct Point { x: i32, y: i32 }
#[repr(C)]
struct Leaf { value: i32 }

#[unsafe(no_mangle)]
pub extern "C" fn integers(count: i32, seed: i32) -> i32 {
    if count < 0 { return -1; }
    let mut values=vec![0_i32; count as usize].into_boxed_slice();
    let mut index=0_i32;
    for item in values.iter_mut() { *item=seed.wrapping_add(index.wrapping_mul(17))&65535; index+=1; }
    let mut sum=0_i32;
    for item in values.iter() { sum=sum.wrapping_add(*item)&65535; }
    sum
}
#[unsafe(no_mangle)]
pub extern "C" fn mutate(count: i32, seed: i32) -> i32 {
    if count < 0 { return -1; }
    let mut values=Vec::with_capacity((count+3) as usize);
    for i in 0..count { values.push(Point { x: seed.wrapping_add(i.wrapping_mul(17))&65535,
                                           y: seed.wrapping_sub(i.wrapping_mul(3))&65535 }); }
    let window=&mut values[(count/4) as usize..];
    for item in window.iter_mut() { item.x=(item.x.wrapping_mul(3).wrapping_add(item.y))&65535; }
    let mut sum=0_i32;
    for item in window.iter() { sum=sum.wrapping_add(item.x^item.y)&65535; }
    sum
}
#[unsafe(no_mangle)]
pub extern "C" fn nodes(count: i32, seed: i32) -> i32 {
    if count < 0 { return -1; }
    let mut values=Vec::with_capacity((count+3) as usize);
    for i in 0..count { values.push(Box::new(Leaf { value: seed.wrapping_add(i.wrapping_mul(17))&65535 })); }
    let mut sum=0_i32;
    let mut index=0_i32;
    for item in values.iter() {
        if index==(seed&15) { break; }
        sum=sum.wrapping_add((index+1).wrapping_mul(item.value))&65535;
        index+=1;
    }
    if count>0 { sum=sum.wrapping_add(values[0].value); }
    sum.wrapping_add(values.len() as i32)&65535
}

#[cfg(layout_probe)]
fn main() {
    println!("&[i32]: size={}, align={}; i32 stride={}",std::mem::size_of::<&[i32]>(),std::mem::align_of::<&[i32]>(),std::mem::size_of::<i32>());
    println!("&mut [Point]: size={}, align={}; Point stride={}",std::mem::size_of::<&mut [Point]>(),std::mem::align_of::<&mut [Point]>(),std::mem::size_of::<Point>());
    println!("&[Box<Leaf>]: size={}, align={}; Box<Leaf> stride={}, payload={}",std::mem::size_of::<&[Box<Leaf>]>(),std::mem::align_of::<&[Box<Leaf>]>(),std::mem::size_of::<Box<Leaf>>(),std::mem::size_of::<Leaf>());
}

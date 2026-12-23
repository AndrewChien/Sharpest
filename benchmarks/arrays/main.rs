#[repr(C)]
#[derive(Clone, Copy, Default)]
struct Point { x: i32, y: i32 }

#[unsafe(no_mangle)]
pub extern "C" fn integers(count: i32, seed: i32) -> i32 {
    if count < 0 { return -1; }
    let mut values = vec![0i32; count as usize].into_boxed_slice();
    for i in 0..count {
        values[i as usize] = seed.wrapping_add(i.wrapping_mul(17)) & 65535;
    }
    let mut sum = 0i32;
    for i in (0..count).rev() {
        sum = sum.wrapping_add(values[i as usize]) & 65535;
    }
    sum
}

#[unsafe(no_mangle)]
pub extern "C" fn points(count: i32, seed: i32) -> i32 {
    if count < 0 { return -1; }
    let mut values = vec![Point::default(); count as usize].into_boxed_slice();
    for i in 0..count {
        values[i as usize] = Point { x: seed.wrapping_add(i.wrapping_mul(17)) & 65535,
                                    y: seed.wrapping_sub(i.wrapping_mul(3)) & 65535 };
    }
    let mut sum = 0i32;
    for i in (0..count).rev() {
        sum = sum.wrapping_add(values[i as usize].x ^ values[i as usize].y) & 65535;
    }
    sum
}

#[cfg(layout_probe)]
fn main() {
    println!("Box<[i32]> handle: size={}, align={}; i32 stride={}",std::mem::size_of::<Box<[i32]>>(),std::mem::align_of::<Box<[i32]>>(),std::mem::size_of::<i32>());
    println!("Box<[Point]> handle: size={}, align={}; Point stride={}",std::mem::size_of::<Box<[Point]>>(),std::mem::align_of::<Box<[Point]>>(),std::mem::size_of::<Point>());
}

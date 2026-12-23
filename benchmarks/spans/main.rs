#[repr(C)]
#[derive(Clone, Copy, Default)]
struct Point { x: i32, y: i32 }

fn window<T>(values: &mut [T], start: usize) -> &mut [T] { &mut values[start..] }

fn fill_integers(values: &mut [i32], seed: i32) {
    for i in 0..values.len() {
        values[i] = seed.wrapping_add((i as i32).wrapping_mul(17)) & 65535;
    }
}
fn fill_points(values: &mut [Point], seed: i32) {
    for i in 0..values.len() {
        values[i] = Point { x: seed.wrapping_add((i as i32).wrapping_mul(17)) & 65535,
                            y: seed.wrapping_sub((i as i32).wrapping_mul(3)) & 65535 };
    }
}

#[unsafe(no_mangle)]
pub extern "C" fn integers(count: i32, seed: i32) -> i32 {
    if count < 0 { return -1; }
    let mut values = vec![0i32; count as usize].into_boxed_slice();
    fill_integers(&mut values, seed);
    let values = window(&mut values, (count / 4) as usize);
    let mut sum = 0i32;
    for i in (0..values.len()).rev() {
        sum = sum.wrapping_add(values[i as usize]) & 65535;
    }
    sum
}

#[unsafe(no_mangle)]
pub extern "C" fn points(count: i32, seed: i32) -> i32 {
    if count < 0 { return -1; }
    let mut values = vec![Point::default(); count as usize].into_boxed_slice();
    fill_points(&mut values, seed);
    let values = window(&mut values, (count / 4) as usize);
    let mut sum = 0i32;
    for i in (0..values.len()).rev() {
        sum = sum.wrapping_add(values[i as usize].x ^ values[i as usize].y) & 65535;
    }
    sum
}

#[cfg(layout_probe)]
fn main() {
    println!("&[i32] handle: size={}, align={}; i32 stride={}",std::mem::size_of::<&[i32]>(),std::mem::align_of::<&[i32]>(),std::mem::size_of::<i32>());
    println!("&mut [Point] handle: size={}, align={}; Point stride={}",std::mem::size_of::<&mut [Point]>(),std::mem::align_of::<&mut [Point]>(),std::mem::size_of::<Point>());
}

#[repr(C)]
struct Leaf { value: i32 }
#[repr(C)]
struct Entry { left: Box<Leaf>, right: Box<Leaf>, tag: i32 }

fn make(n: i32) -> Box<Leaf> { Box::new(Leaf { value: n & 65535 }) }
fn read(values: &[Box<Leaf>], depth: i32) -> i32 {
    if depth <= 0 {
        return values.iter().enumerate().fold(0_i32, |sum,(i,value)|
            sum.wrapping_add((i as i32 + 1).wrapping_mul(value.value)) & 65535);
    }
    (3*read(values,depth-1) + 5*read(values,depth-1) + depth) & 65535
}
fn read_entries(values: &[Entry], depth: i32) -> i32 {
    if depth <= 0 {
        return values.iter().fold(0_i32, |sum,value|
            (sum + value.left.value + 3*value.right.value + value.tag) & 65535);
    }
    (3*read_entries(values,depth-1) + 5*read_entries(values,depth-1) + depth) & 65535
}

#[unsafe(no_mangle)]
pub extern "C" fn prefix(count: i32, seed: i32) -> i32 {
    let count = count.max(0);
    let mut values = Vec::with_capacity(count as usize);
    for i in 0..count {
        if i == (seed & 15) { return (read(&values,3) + values.len() as i32) & 65535; }
        values.push(make(seed.wrapping_add(i.wrapping_mul(17))));
    }
    (read(&values,3) + values.len() as i32) & 65535
}

#[unsafe(no_mangle)]
pub extern "C" fn grow(count: i32, seed: i32) -> i32 {
    let count = count.max(0);
    let mut values = Vec::with_capacity(1);
    for i in 0..count {
        let n = seed.wrapping_add(i.wrapping_mul(17)) & 65535;
        values.push(Entry { left: make(n),right: make(n+1),tag: (n+2)&65535 });
    }
    (read_entries(&values,3) + values.len() as i32) & 65535
}

#[cfg(layout_probe)]
fn main() {
    println!("Vec<Box<Leaf>>: size={}, align={}; Box<Leaf> stride={}, payload={}",std::mem::size_of::<Vec<Box<Leaf>>>(),std::mem::align_of::<Vec<Box<Leaf>>>(),std::mem::size_of::<Box<Leaf>>(),std::mem::size_of::<Leaf>());
    println!("Vec<Entry>: size={}, align={}; Entry stride={}, align={}, offsets={}/{}/{}",std::mem::size_of::<Vec<Entry>>(),std::mem::align_of::<Vec<Entry>>(),std::mem::size_of::<Entry>(),std::mem::align_of::<Entry>(),std::mem::offset_of!(Entry,left),std::mem::offset_of!(Entry,right),std::mem::offset_of!(Entry,tag));
}

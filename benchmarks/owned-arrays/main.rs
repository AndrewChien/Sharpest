#[repr(C)]
struct Leaf { value: i32 }
#[repr(C)]
struct Entry { left: Box<Leaf>, right: Box<Leaf>, tag: i32 }

fn make(n: i32) -> Box<Leaf> { Box::new(Leaf { value: n & 65535 }) }
fn read_nodes(values: &[Box<Leaf>], depth: i32) -> i32 {
    if depth <= 0 { return (values[0].value + 3*values[1].value + 5*values[2].value) & 65535; }
    (3*read_nodes(values,depth-1) + 5*read_nodes(values,depth-1) + depth) & 65535
}
fn read_entries(values: &[Entry], depth: i32) -> i32 {
    if depth <= 0 { return (values[0].left.value + 3*values[0].right.value + 5*values[1].left.value +
                           7*values[1].right.value + values[0].tag + values[1].tag) & 65535; }
    (3*read_entries(values,depth-1) + 5*read_entries(values,depth-1) + depth) & 65535
}

#[unsafe(no_mangle)]
pub extern "C" fn nodes(count: i32, seed: i32) -> i32 {
    let mut sum = seed & 65535;
    for i in 0..count {
        let n = seed.wrapping_add(i.wrapping_mul(17)) & 65535;
        let mut values = vec![make(n), make(n+1), make(n+2)].into_boxed_slice();
        let old = std::mem::replace(&mut values[1],make(n+3));
        sum = (sum + read_nodes(&values,3) + old.value) & 65535;
    }
    sum
}

#[unsafe(no_mangle)]
pub extern "C" fn entries(count: i32, seed: i32) -> i32 {
    let mut sum = seed & 65535;
    for i in 0..count {
        let n = seed.wrapping_add(i.wrapping_mul(17)) & 65535;
        let mut values = vec![Entry { left: make(n),right: make(n+1),tag: (n+2)&65535 },
                              Entry { left: make(n+3),right: make(n+4),tag: (n+5)&65535 }].into_boxed_slice();
        let old = std::mem::replace(&mut values[1].left,make(n+6));
        sum = (sum + read_entries(&values,3) + old.value) & 65535;
    }
    sum
}

#[cfg(layout_probe)]
fn main() {
    println!("Box<[Box<Leaf>]>: size={}, align={}; Box<Leaf> stride={}, payload={}",std::mem::size_of::<Box<[Box<Leaf>]>>(),std::mem::align_of::<Box<[Box<Leaf>]>>(),std::mem::size_of::<Box<Leaf>>(),std::mem::size_of::<Leaf>());
    println!("Box<[Entry]>: size={}, align={}; Entry stride={}, align={}, offsets={}/{}/{}",std::mem::size_of::<Box<[Entry]>>(),std::mem::align_of::<Box<[Entry]>>(),std::mem::size_of::<Entry>(),std::mem::align_of::<Entry>(),std::mem::offset_of!(Entry,left),std::mem::offset_of!(Entry,right),std::mem::offset_of!(Entry,tag));
}

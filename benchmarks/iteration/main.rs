#[repr(C)]
struct Leaf { value: i32 }
#[repr(C)]
struct Entry { left: Box<Leaf>, right: Box<Leaf>, tag: i32 }

fn make(n: i32) -> Box<Leaf> { Box::new(Leaf { value: n & 65535 }) }
fn build(count: i32,seed: i32) -> Vec<Box<Leaf>> {
    let mut values=Vec::with_capacity(count as usize);
    for i in 0..count { values.push(make(seed.wrapping_add(i.wrapping_mul(17)))); }
    values
}
fn consume(it: std::vec::IntoIter<Box<Leaf>>,stop: i32) -> i32 {
    let mut index=0;
    let mut sum=0_i32;
    for item in it {
        if index==stop { break; }
        sum=sum.wrapping_add((index+1_i32).wrapping_mul(item.value)) & 65535;
        index+=1;
    }
    (sum+index)&65535
}
fn take(value: Box<Leaf>) -> i32 { value.value }
#[unsafe(no_mangle)]
pub extern "C" fn nodes(count: i32,seed: i32) -> i32 {
    consume(build(count.max(0),seed).into_iter(),seed&15)
}
#[unsafe(no_mangle)]
pub extern "C" fn arrays(count: i32,seed: i32) -> i32 {
    let values=build(count.max(0),seed).into_boxed_slice();
    consume(values.into_vec().into_iter(),seed&15)
}
#[unsafe(no_mangle)]
pub extern "C" fn entries(count: i32,seed: i32) -> i32 {
    let count=count.max(0);
    let mut values=Vec::with_capacity(count as usize);
    for i in 0..count {
        let n=seed.wrapping_add(i.wrapping_mul(17))&65535;
        values.push(Entry { left: make(n),right: make(n+1),tag: (n+2)&65535 });
    }
    let mut index=0;
    let mut sum=0;
    for item in values.into_iter() {
        if index==(seed&15) { break; }
        sum=(sum+take(item.left)+3*item.right.value+item.tag)&65535;
        index+=1;
    }
    (sum+index)&65535
}

#[cfg(layout_probe)]
fn main() {
    println!("IntoIter<Box<Leaf>>: size={}, align={}; Box<Leaf> stride={}, payload={}",std::mem::size_of::<std::vec::IntoIter<Box<Leaf>>>(),std::mem::align_of::<std::vec::IntoIter<Box<Leaf>>>(),std::mem::size_of::<Box<Leaf>>(),std::mem::size_of::<Leaf>());
    println!("IntoIter<Entry>: size={}, align={}; Entry stride={}, align={}, offsets={}/{}/{}",std::mem::size_of::<std::vec::IntoIter<Entry>>(),std::mem::align_of::<std::vec::IntoIter<Entry>>(),std::mem::size_of::<Entry>(),std::mem::align_of::<Entry>(),std::mem::offset_of!(Entry,left),std::mem::offset_of!(Entry,right),std::mem::offset_of!(Entry,tag));
}

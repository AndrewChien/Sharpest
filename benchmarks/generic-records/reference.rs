#[repr(C)]
struct Packet<T> { kind: i32, value: T }
#[repr(C)]
#[derive(PartialEq)]
struct Pair<T> { first: T, second: T }
impl<T: Copy> Pair<T> { fn swap(&self) -> Self { Self { first:self.second, second:self.first } } }
struct Direct { value: Box<[u16]> }
struct Leaf { value:i32 }
struct Empty;
#[inline(never)]
fn select<T>(first:Packet<T>,second:Packet<T>,flag:i32)->Packet<T>{if flag!=0{first}else{second}}

#[unsafe(no_mangle)]
pub extern "C" fn choose(a:i32,b:i32,flag:i32)->i32 {
    let first=Packet{kind:flag,value:a};let second=Packet{kind:flag,value:b};
    (if flag!=0 {first}else{second}).value
}
#[unsafe(no_mangle)]
pub extern "C" fn swapped(a:i32,b:i32,_ignored:i32)->i32 {
    let pair=Pair{first:a,second:b};let swapped=pair.swap();
    swapped.first.wrapping_shl(16)^swapped.second^1
}
#[unsafe(no_mangle)]
pub extern "C" fn pack(a:i32,b:i32,flag:i32)->i32 {
    let first=Packet{kind:flag,value:a as u8};let second=Packet{kind:flag,value:b as u8};
    let wide_first=Packet{kind:flag,value:a as u16};let wide_second=Packet{kind:flag,value:b as u16};
    let small=if flag!=0 {first}else{second};let wide=if flag!=0 {wide_first}else{wide_second};
    ((small.value as i32)<<16)^wide.value as i32
}
#[unsafe(no_mangle)]
pub extern "C" fn equal(a:i32,b:i32,_ignored:i32)->i32 {
    let first=Pair{first:a,second:b};let second=Pair{first:b,second:a};
    (first==second) as i32
}
#[unsafe(no_mangle)]
pub extern "C" fn hash(a:i32,b:i32,_ignored:i32)->i32 {
    let pair=Pair{first:a,second:b};pair.first.wrapping_mul(-1521134295).wrapping_add(pair.second)
}
#[unsafe(no_mangle)]
pub extern "C" fn owned(a:i32,b:i32,flag:i32)->i32 {
    let first=Packet{kind:7,value:Box::new(Leaf{value:a})};let second=Packet{kind:7,value:Box::new(Leaf{value:b})};
    select(first,second,flag).value.value
}
fn fill(length:i32,seed:i32,step:i32)->Box<[u16]> {
    assert!(length>=0);
    let mut result=vec![0u16;length as usize].into_boxed_slice();
    for (i,unit) in result.iter_mut().enumerate(){*unit=seed.wrapping_add((i as i32).wrapping_mul(step)) as u16;}
    result
}
#[unsafe(no_mangle)]
pub extern "C" fn buffer(length:i32,seed:i32)->i32 {
    let first=Packet{kind:7,value:fill(length,seed,31)};let second=Packet{kind:7,value:fill(length,seed,17)};
    first.value.iter().zip(second.value.iter()).fold(length,|r,(&a,&b)|r.wrapping_mul(31)^a as i32^b as i32)
}
#[unsafe(no_mangle)]
pub extern "C" fn direct(length:i32,seed:i32)->i32 {
    let first=Direct{value:fill(length,seed,31)};let second=Direct{value:fill(length,seed,17)};
    first.value.iter().zip(second.value.iter()).fold(length,|r,(&a,&b)|r.wrapping_mul(31)^a as i32^b as i32)
}

#[cfg(layout_probe)]
fn main() {
    use std::mem::{size_of,align_of,offset_of};
    macro_rules! layout {($name:expr,$ty:ty,$a:ident,$b:ident)=>{
        println!("{}: size={}, align={}, offsets={},{}",$name,size_of::<$ty>(),align_of::<$ty>(),offset_of!($ty,$a),offset_of!($ty,$b));
    }}
    layout!("Packet<int>",Packet<i32>,kind,value);
    layout!("Packet<byte>",Packet<u8>,kind,value);
    layout!("Packet<bool>",Packet<bool>,kind,value);
    layout!("Packet<char>",Packet<u16>,kind,value);
    layout!("Packet<Leaf>",Packet<Box<Leaf>>,kind,value);
    layout!("Packet<char[]>",Packet<Box<[u16]>>,kind,value);
    layout!("Packet<Empty>",Packet<Empty>,kind,value);
    layout!("Pair<int>",Pair<i32>,first,second);
}

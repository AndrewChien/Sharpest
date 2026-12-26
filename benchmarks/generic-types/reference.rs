#[repr(C)]
struct Pair<A,B> { first:A, second:B }
struct Slot<T> { value:T }
impl<T> Slot<T> {
    #[inline(never)]
    fn replace(&mut self,next:T)->T { std::mem::replace(&mut self.value,next) }
}
fn make<A,B>(first:A,second:B)->Pair<A,B> { Pair{first,second} }

#[unsafe(no_mangle)]
pub extern "C" fn choose_pair(first:i32,second:i32,selector:i32)->i32 {
    let pair=make(first,second);
    if selector!=0 {pair.first} else {pair.second}
}
#[unsafe(no_mangle)]
pub extern "C" fn pack(first:i32,second:i32)->i32 {
    let pair=make(first as u8,second as u16);
    ((pair.first as i32)<<16)^pair.second as i32
}
#[unsafe(no_mangle)]
pub extern "C" fn replace(first:i32,second:i32)->i32 {
    let mut slot=Slot{value:first};
    let previous=slot.replace(second);
    previous.wrapping_shl(16)^slot.value
}

#[cfg(layout_probe)]
fn main() {
    println!("Pair<i32,i32> {} {} {} {}",std::mem::size_of::<Pair<i32,i32>>(),std::mem::align_of::<Pair<i32,i32>>(),std::mem::offset_of!(Pair<i32,i32>,first),std::mem::offset_of!(Pair<i32,i32>,second));
    println!("Pair<u8,u16> {} {} {} {}",std::mem::size_of::<Pair<u8,u16>>(),std::mem::align_of::<Pair<u8,u16>>(),std::mem::offset_of!(Pair<u8,u16>,first),std::mem::offset_of!(Pair<u8,u16>,second));
    println!("Slot<i32> {} {} {}",std::mem::size_of::<Slot<i32>>(),std::mem::align_of::<Slot<i32>>(),std::mem::offset_of!(Slot<i32>,value));
}

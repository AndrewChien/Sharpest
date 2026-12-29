#[repr(C)]
struct Triple{first:i32,second:i32,third:i32}
impl Triple{
    fn new(first:i32,third:i32)->Box<Self>{
        let mut value=Box::new(Self{first:3,second:7,third:11});
        value.first=first;value.third=third;
        #[cfg(observed)] std::hint::black_box(&*value as *const Self);
        value
    }
    fn code(&self)->i32{self.first.wrapping_mul(31).wrapping_add(self.second.wrapping_mul(7)).wrapping_add(self.third)}
}
#[repr(C)]
struct Leaf{value:i32}
impl Leaf{
    fn new(value:i32)->Box<Self>{
        let item=Box::new(Self{value});
        #[cfg(observed)] std::hint::black_box(&*item as *const Self);
        item
    }
}
#[repr(C)]
struct Entry{item:Box<Leaf>,tag:i32}
impl Entry{
    fn new(item:Box<Leaf>,tag:i32)->Box<Self>{
        let mut value=Box::new(Self{item:Leaf::new(1),tag:5});
        #[cfg(observed)] std::hint::black_box(&*value as *const Self);
        value.item=item;value.tag=tag;
        value
    }
}
#[repr(C)]
struct Value<T>{value:T}
impl<T:Default> Value<T>{
    fn new(value:T)->Box<Self>{
        let mut item=Box::new(Self{value:T::default()});
        item.value=value;
        #[cfg(observed)] std::hint::black_box(&*item as *const Self);
        item
    }
}
#[repr(C)]
struct Counter{value:i32}
impl Counter{
    fn new()->Box<Self>{
        let value=Box::new(Self{value:21});
        #[cfg(observed)] std::hint::black_box(&*value as *const Self);
        value
    }
}
fn mark(trace:&mut i32,n:i32)->i32{*trace=trace.wrapping_mul(17).wrapping_add(n);n}

#[unsafe(no_mangle)]
pub extern "C" fn scalar(a:i32,b:i32,c:i32)->i32{
    let mut trace=0;let third=mark(&mut trace,a);let first=mark(&mut trace,b);
    let mut value=Triple::new(first,third);value.second=value.second.wrapping_add(c);value.code()^trace^c
}
#[unsafe(no_mangle)]
pub extern "C" fn owned(a:i32,b:i32,c:i32)->i32{
    let input=Leaf::new(a);let mut value=Entry::new(input,b);value.item=Leaf::new(c);
    value.item.value.wrapping_mul(31).wrapping_add(value.tag)
}
#[unsafe(no_mangle)]
pub extern "C" fn generic(a:i32,b:i32,c:i32)->i32{Value::new(a).value.wrapping_mul(b).wrapping_add(c)}
#[unsafe(no_mangle)]
pub extern "C" fn defaults(a:i32,b:i32,c:i32)->i32{let zero=Counter::new();let mut value=Counter::new();value.value=b.wrapping_mul(3);zero.value.wrapping_add(value.value)^a.wrapping_add(c)}

#[unsafe(no_mangle)]
pub extern "C" fn layout(which:i32)->i32{
    use std::mem::{align_of,size_of,offset_of};
    [size_of::<Box<Entry>>(),size_of::<Triple>(),size_of::<Leaf>(),size_of::<Entry>(),
        align_of::<Entry>(),offset_of!(Entry,item),offset_of!(Entry,tag),size_of::<Value<i32>>()][which as usize] as i32
}

// prepare freezes the existing allocator observer separately from the normal Rust build.
#[cfg(observed)]
include!("observer.rs");

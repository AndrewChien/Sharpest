use std::ffi::c_void;

#[repr(C)]
struct Position { offset: i32, record_index: i32, line_number: i32 }
impl Position {
    fn new(offset:i32, record_index:i32, line_number:i32)->Self { Self {offset,record_index,line_number} }
    fn sum(&self)->i32 { self.offset.wrapping_add(self.record_index).wrapping_add(self.line_number) }
}

struct Stamp {value:i32}
impl Stamp { fn new()->Self {Self{value:7}} }

struct Counter {value:i32}
impl Counter {
    fn new(seed:i32,rounds:i32)->Self {
        let mut value=seed;
        for i in 0..(rounds&7) {value=value.wrapping_mul(33).wrapping_add(i);}
        Self {value}
    }
}

#[unsafe(no_mangle)]
pub extern "C" fn retained(offset:i32,record_index:i32,line_number:i32)->i32 {Position::new(offset,record_index,line_number).sum()}
#[unsafe(no_mangle)]
pub extern "C" fn stamp(kind:i32)->i32 {let value=if kind==0 {Stamp::new()}else{Stamp{value:0}};value.value}
#[unsafe(no_mangle)]
pub extern "C" fn evolve(seed:i32,rounds:i32)->i32 {Counter::new(seed,rounds).value}

#[link(name="kernel32")]
unsafe extern "system" {
    fn GetProcessHeap()->*mut c_void;
    fn HeapAlloc(heap:*mut c_void,flags:u32,size:usize)->*mut c_void;
    fn HeapFree(heap:*mut c_void,flags:u32,pointer:*mut c_void)->i32;
}
struct Buffer {data:*mut i32,len:usize}
impl Buffer {
    fn new(length:usize,seed:i32)->Self {
        if length==0 {return Self{data:std::ptr::null_mut(),len:0};}
        let data=unsafe{HeapAlloc(GetProcessHeap(),0,length*4)} as *mut i32;
        if data.is_null(){std::process::abort();}
        for i in 0..length {unsafe{data.add(i).write(seed.wrapping_add(i as i32));}}
        Self{data,len:length}
    }
    fn sum(&self)->i32 {
        let mut total=0i32;
        for i in 0..self.len {total=total.wrapping_add(unsafe{self.data.add(i).read()});}
        total
    }
}
impl Drop for Buffer {
    fn drop(&mut self){if !self.data.is_null() && unsafe{HeapFree(GetProcessHeap(),0,self.data.cast())}==0 {std::process::abort();}}
}
#[unsafe(no_mangle)]
pub extern "C" fn buffer(length:i32,seed:i32)->i32 {
    if length<0{return -1;}
    Buffer::new(length as usize,seed).sum()
}

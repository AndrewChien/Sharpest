use std::ffi::c_void;
#[repr(C)]
#[derive(Clone,Copy)]
struct FieldRange {start:i32,length:i32,quoted:bool}
struct Row<'a>{line:&'a [u16],ranges:&'a [FieldRange]}
impl<'a> Row<'a>{
    fn get_span(&self,index:usize)->&'a [u16]{
        if index>=self.ranges.len(){return &[];}
        let range=self.ranges[index];
        let raw=&self.line[range.start as usize..(range.start+range.length) as usize];
        if range.quoted&&raw.len()>=2 {return &raw[1..raw.len()-1];}
        raw
    }
}
fn empty_chain(count:i32)->&'static [u16]{if count==0 {&[]}else{empty_chain(count-1)}}
#[unsafe(no_mangle)]
pub extern "C" fn empty(first:i32,second:i32,third:i32)->i32{
    (empty_chain(first&7)[..].len() as i32).wrapping_add(first).wrapping_add(second).wrapping_add(third)
}
fn window_view(data:&[u16],start:usize,tail:usize)->&[u16]{&data[start..data.len()-tail]}
#[unsafe(no_mangle)]
pub unsafe extern "C" fn window(data:*const u16,length:i32,start:i32,tail:i32)->i32{
    // Same externally validated descriptor domain as Sharpest's C ABI.
    if length<0||(!data.is_null()&&data as usize%2!=0)||(length>0&&data.is_null()){std::process::abort();}
    let data=if length==0 {&[]}else{unsafe{std::slice::from_raw_parts(data,length as usize)}};
    let view=window_view(data,start as usize,tail as usize);
    if view.is_empty(){0}else{view[0] as i32+view[view.len()-1] as i32+view.len() as i32}
}
#[link(name="kernel32")]
unsafe extern "system" {
    fn GetProcessHeap()->*mut c_void;
    fn HeapAlloc(heap:*mut c_void,flags:u32,size:usize)->*mut c_void;
    fn HeapFree(heap:*mut c_void,flags:u32,pointer:*mut c_void)->i32;
}
struct Buffer<T>{data:*mut T,len:usize}
impl<T> Buffer<T>{
    fn new(len:usize,mut value:impl FnMut(usize)->T)->Self{
        if len==0{return Self{data:std::ptr::NonNull::<T>::dangling().as_ptr(),len:0};}
        let data=unsafe{HeapAlloc(GetProcessHeap(),0,len*std::mem::size_of::<T>())} as *mut T;
        if data.is_null(){std::process::abort();}
        for i in 0..len{unsafe{data.add(i).write(value(i));}}
        Self{data,len}
    }
    fn as_slice(&self)->&[T]{unsafe{std::slice::from_raw_parts(self.data,self.len)}}
}
impl<T> Drop for Buffer<T>{fn drop(&mut self){if self.len!=0&&unsafe{HeapFree(GetProcessHeap(),0,self.data.cast())}==0 {std::process::abort();}}}
#[unsafe(no_mangle)]
pub extern "C" fn retained(length:i32,rounds:i32,seed:i32)->i32{
    if length<0{return -1;}
    let line=Buffer::new(length as usize+2,|i|if i==0||i==length as usize+1{34}else{seed.wrapping_add(((i-1) as i32).wrapping_mul(17)) as u16});
    let ranges=Buffer::new(2,|i|if i==0{FieldRange{start:1,length,quoted:false}}else{FieldRange{start:0,length:length+2,quoted:true}});
    let row=Row{line:line.as_slice(),ranges:ranges.as_slice()};
    let mut total=0i32;
    for _ in 0..(rounds&7){for i in 0..4{
        let field=row.get_span(i);total=total.wrapping_add(field.len() as i32);
        if !field.is_empty(){total=total.wrapping_add(field[0] as i32).wrapping_add(field[field.len()-1] as i32);}
    }}
    total
}

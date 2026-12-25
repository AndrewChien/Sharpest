use std::ffi::c_void;
#[repr(C)]
#[derive(Clone,Copy)]
struct FieldRange {start:i32,length:i32}
#[derive(Clone,Copy)]
struct BorrowedRow<'a> {line:&'a [u16],ranges:&'a [FieldRange],record_index:i32,line_number:i32,tag:i32}
impl<'a> BorrowedRow<'a> {
    fn new(line:&'a [u16],ranges:&'a [FieldRange],record_index:i32,line_number:i32,tag:i32)->Self {
        Self{line,ranges,record_index,line_number,tag}
    }
    fn count(&self)->usize {self.ranges.len()}
    fn get_span(&self,index:usize)->&'a [u16] {
        let range=self.ranges[index];
        &self.line[range.start as usize..(range.start+range.length) as usize]
    }
}
fn echo(row:BorrowedRow<'_>)->BorrowedRow<'_> {row}
#[derive(Clone,Copy)]
struct SnapshotRow<'a> {_line:&'a [u16],value:i32}
impl<'a> SnapshotRow<'a> {
    fn new(line:&'a [u16],seed:i32)->Self {
        let mut row=Self{_line:line,value:seed};
        let snapshot=row;
        row.value=seed.wrapping_add(1);
        row.value=Self::capture(snapshot,row.value);
        row
    }
    fn capture(snapshot:Self,_next:i32)->i32 {snapshot.value}
}
#[unsafe(no_mangle)]
pub extern "C" fn snapshot(record_index:i32,line_number:i32,seed:i32)->i32 {
    let row=SnapshotRow::new(&[],seed);
    record_index.wrapping_add(line_number).wrapping_add(row.value)
}
#[unsafe(no_mangle)]
pub extern "C" fn metadata(record_index:i32,line_number:i32,tag:i32)->i32 {
    let row=BorrowedRow::new(&[],&[],record_index,line_number,tag);
    echo(row).record_index.wrapping_add(row.line_number).wrapping_add(row.tag)
}
#[link(name="kernel32")]
unsafe extern "system" {
    fn GetProcessHeap()->*mut c_void;
    fn HeapAlloc(heap:*mut c_void,flags:u32,size:usize)->*mut c_void;
    fn HeapFree(heap:*mut c_void,flags:u32,pointer:*mut c_void)->i32;
}
struct Buffer<T> {data:*mut T,len:usize}
impl<T> Buffer<T> {
    fn new(len:usize,mut value:impl FnMut(usize)->T)->Self {
        if len==0 {return Self{data:std::ptr::NonNull::<T>::dangling().as_ptr(),len:0};}
        let data=unsafe{HeapAlloc(GetProcessHeap(),0,len*std::mem::size_of::<T>())} as *mut T;
        if data.is_null(){std::process::abort();}
        for i in 0..len {unsafe{data.add(i).write(value(i));}}
        Self{data,len}
    }
    fn as_slice(&self)->&[T] {unsafe{std::slice::from_raw_parts(self.data,self.len)}}
}
impl<T> Drop for Buffer<T> {
    fn drop(&mut self){if self.len!=0 && unsafe{HeapFree(GetProcessHeap(),0,self.data.cast())}==0 {std::process::abort();}}
}
#[unsafe(no_mangle)]
pub extern "C" fn retained(length:i32,rounds:i32,seed:i32)->i32 {
    if length<0{return -1;}
    let line=Buffer::new(length as usize,|i|seed.wrapping_add((i as i32).wrapping_mul(17)) as u16);
    let ranges=Buffer::new(length as usize,|i|FieldRange{start:i as i32,length:1});
    let row=BorrowedRow::new(line.as_slice(),ranges.as_slice(),seed,length,7);
    let copy=echo(row);
    let mut total=0i32;
    for _ in 0..(rounds&7) {
        for i in 0..copy.count() {
            total=total.wrapping_add(copy.get_span(i)[0] as i32).wrapping_add(copy.record_index)
                .wrapping_add(copy.line_number).wrapping_add(copy.tag);
        }
    }
    total
}

trait Selector {
    fn select<'a>(&self, first: &'a [u16], second: &'a [u16], which: i32) -> &'a [u16];
}
struct Select;
impl Selector for Select {
    fn select<'a>(&self, a: &'a [u16], b: &'a [u16], which: i32) -> &'a [u16] {
        match which { 0 => a, 1 => b, _ => &[] }
    }
}
trait BufferView { fn view(&self) -> &[u16]; }
struct Buffer { data: Box<[u16]> }
impl BufferView for Buffer { fn view(&self) -> &[u16] { &self.data } }
fn select<'a, T: Selector>(selector: &T, a: &'a [u16], b: &'a [u16], which: i32) -> &'a [u16] {
    selector.select(a, b, which)
}
fn view<T: BufferView>(buffer: &T) -> &[u16] { buffer.view() }
fn fold(value: &[u16]) -> i32 {
    value.iter().fold(value.len() as i32, |result, &unit| result.wrapping_mul(31) ^ i32::from(unit))
}
unsafe fn input<'a>(data: *const u16, length: i32) -> &'a [u16] {
    assert!(length >= 0 && (length == 0 || !data.is_null()) && (data.is_null() || data.addr() % 2 == 0));
    if length == 0 { &[] } else { unsafe { std::slice::from_raw_parts(data, length as usize) } }
}
#[unsafe(no_mangle)]
pub unsafe extern "C" fn choose(a: *const u16, n: i32, b: *const u16, m: i32, which: i32, start: i32) -> i32 {
    assert!(start >= 0);
    fold(&select(&Select, unsafe { input(a, n) }, unsafe { input(b, m) }, which)[start as usize..])
}
#[unsafe(no_mangle)]
pub unsafe extern "C" fn direct(a: *const u16, n: i32, b: *const u16, m: i32, which: i32, start: i32) -> i32 {
    assert!(start >= 0);
    fold(&Select.select(unsafe { input(a, n) }, unsafe { input(b, m) }, which)[start as usize..])
}
#[unsafe(no_mangle)]
pub extern "C" fn owned(length: i32, seed: i32) -> i32 {
    assert!(length >= 0);
    let mut buffer = Box::new(Buffer { data: vec![0u16; length as usize].into_boxed_slice() });
    for i in 0..length { buffer.data[i as usize] = seed.wrapping_add(i.wrapping_mul(31)) as u16; }
    fold(view(buffer.as_ref()))
}
#[cfg(layout_probe)]
fn main() {
    println!("Selector size={} align={}", size_of::<Select>(), align_of::<Select>());
    println!("Buffer payload size={} align={}", size_of::<Buffer>(), align_of::<Buffer>());
    println!("Buffer handle size={} align={}", size_of::<Box<Buffer>>(), align_of::<Box<Buffer>>());
    println!("View size={} align={}", size_of::<&[u16]>(), align_of::<&[u16]>());
}

use std::{char, ptr, slice, str};

fn abort() -> ! { std::process::exit(70) }
fn range(data: usize, length: i32, width: usize) -> (usize,usize) {
    if length < 0 || (length != 0 && data == 0) || data % width != 0 { abort(); }
    let bytes = (length as usize).checked_mul(width).unwrap_or_else(|| abort());
    (data, data.checked_add(bytes).unwrap_or_else(|| abort()))
}
fn validate(a: usize, n: i32, aw: usize, b: usize, m: i32, bw: usize, written: *mut i32, error: *mut i32) {
    let (a,ae) = range(a,n,aw);
    let (b,be) = range(b,m,bw);
    if written.is_null() || error.is_null() || (written as usize) % 4 != 0 || (error as usize) % 4 != 0 { abort(); }
    if n != 0 && m != 0 && a < be && b < ae { abort(); }
}
unsafe fn input<'a,T>(data: *const T, length: i32) -> &'a [T] {
    if length == 0 { &[] } else { unsafe { slice::from_raw_parts(data,length as usize) } }
}
unsafe fn output<'a,T>(data: *mut T, length: i32) -> &'a mut [T] {
    if length == 0 { &mut [] } else { unsafe { slice::from_raw_parts_mut(data,length as usize) } }
}
unsafe fn finish(result: Result<usize,i32>, written: *mut i32, error: *mut i32) -> i32 {
    let (success,n,e) = match result { Ok(n) => (1,n as i32,-1), Err(e) => (0,0,e) };
    unsafe { ptr::write(written,n); ptr::write(error,e); }
    success
}
fn decode_into(source: &[u8], destination: &mut [u16]) -> Result<usize,i32> {
    let text = str::from_utf8(source).map_err(|e| e.valid_up_to() as i32)?;
    let count = text.encode_utf16().count();
    if count > destination.len() { return Err(-1); }
    for (to,value) in destination.iter_mut().zip(text.encode_utf16()) { *to = value; }
    Ok(count)
}
fn encode_into(source: &[u16], destination: &mut [u8]) -> Result<usize,i32> {
    let (mut count,mut offset) = (0usize,0usize);
    for value in char::decode_utf16(source.iter().copied()) {
        let scalar = value.map_err(|_| offset as i32)?;
        let width = scalar.len_utf8();
        if count > i32::MAX as usize - width { return Err(offset as i32); }
        count += width; offset += scalar.len_utf16();
    }
    if count > destination.len() { return Err(-1); }
    let mut at = 0;
    for value in char::decode_utf16(source.iter().copied()) {
        let mut bytes = [0u8;4];
        let encoded = value.unwrap().encode_utf8(&mut bytes).as_bytes();
        destination[at..at+encoded.len()].copy_from_slice(encoded); at += encoded.len();
    }
    Ok(count)
}

#[unsafe(no_mangle)]
pub unsafe extern "C" fn decode(source: *const u8, length: i32, destination: *mut u16, capacity: i32, written: *mut i32, error: *mut i32) -> i32 {
    validate(source as usize,length,1,destination as usize,capacity,2,written,error);
    // Both slice borrows end before aliased external scalar outputs are copied back.
    let result = unsafe { decode_into(input(source,length),output(destination,capacity)) };
    unsafe { finish(result,written,error) }
}
#[unsafe(no_mangle)]
pub unsafe extern "C" fn encode(source: *const u16, length: i32, destination: *mut u8, capacity: i32, written: *mut i32, error: *mut i32) -> i32 {
    validate(source as usize,length,2,destination as usize,capacity,1,written,error);
    let result = unsafe { encode_into(input(source,length),output(destination,capacity)) };
    unsafe { finish(result,written,error) }
}

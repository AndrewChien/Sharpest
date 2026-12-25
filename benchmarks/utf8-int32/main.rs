fn parse(data: &[u8]) -> Option<i32> {
    std::str::from_utf8(data).ok()?.parse::<i32>().ok()
}

#[unsafe(no_mangle)]
pub extern "C" fn packed(a: i32, b: i32, c: i32, d: i32, length: i32, part: i32) -> i32 {
    let mut data=[0u8;16];
    for (chunk,value) in data.chunks_exact_mut(4).zip([a,b,c,d]) {
        chunk.copy_from_slice(&value.to_le_bytes());
    }
    let value=parse(&data[..length as usize]);
    if part==0 { i32::from(value.is_some()) } else { value.unwrap_or(0) }
}

#[unsafe(no_mangle)]
pub extern "C" fn zeros(length: i32, kind: i32) -> i32 {
    if length<0 { return -2; }
    let mut data=vec![b'0';length as usize];
    if !data.is_empty() {
        if kind==1 || kind==3 { data[length as usize-1]=b'7'; }
        if kind==2 { data[length as usize-1]=b'x'; }
        if kind==3 { data[0]=b'-'; }
    }
    parse(&data).unwrap_or(-1)
}

fn text(kind: i32) -> &'static str {
    if kind == 0 { return concat!("A", "B"); }
    if kind == 1 { return concat!("A\0", "中😀"); }
    if kind == 2 { return concat!("e", "\u{301}"); }
    if kind == 3 { return concat!(r"A\B", "中\"C"); }
    if kind == 4 { return concat!("", ""); }
    if kind == 5 { return concat!("A", "中", "😀", "\0"); }
    if kind == 6 { return concat!("A", concat!("中", concat!("😀", "\0"))); }
    if kind == 7 { return concat!("0123456789abcdef", "0123456789abcdef", "0123456789abcdef", "0123456789abcdef"); }
    ""
}

fn hash(text: &str, seed: i32) -> i32 {
    text.bytes().fold(seed, |value, byte| value.wrapping_mul(16777619) ^ i32::from(byte))
}

#[unsafe(no_mangle)]
pub extern "C" fn read_byte(kind: i32, index: i32) -> i32 {
    let bytes = text(kind).as_bytes();
    if index < 0 { return bytes.len() as i32; }
    bytes.get(index as usize).map_or(-1, |&byte| i32::from(byte))
}

#[unsafe(no_mangle)]
pub extern "C" fn literal(kind: i32, seed: i32) -> i32 {
    hash(text(kind), seed)
}

#[unsafe(no_mangle)]
pub extern "C" fn dynamic(length: i32, seed: i32) -> i32 {
    let mut bytes = vec![0; usize::try_from(length).unwrap()];
    for (i, byte) in bytes.iter_mut().enumerate() { *byte = (32 + ((i as i32).wrapping_add(seed) & 63)) as u8; }
    hash(&String::from_utf8(bytes).unwrap(), seed)
}

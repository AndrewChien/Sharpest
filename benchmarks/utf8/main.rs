use std::str::from_utf8;

#[unsafe(no_mangle)]
pub extern "C" fn decode4(packed: i32, length: i32, start: i32) -> i32 {
    if start < 0 || start >= length { return -1; }
    let bytes = packed.to_le_bytes();
    let input = &bytes[start as usize..length as usize];
    let valid = match from_utf8(input) {
        Ok(text) => text,
        Err(error) => from_utf8(&input[..error.valid_up_to()]).unwrap(),
    };
    match valid.chars().next() {
        Some(scalar) => scalar as i32 | ((scalar.len_utf8() as i32) << 21),
        None => -1,
    }
}

#[unsafe(no_mangle)]
pub extern "C" fn count4(packed: i32, length: i32, _unused: i32) -> i32 {
    let bytes = packed.to_le_bytes();
    match from_utf8(&bytes[..length as usize]) {
        Ok(text) => text.chars().count() as i32,
        Err(error) => !(error.valid_up_to() as i32),
    }
}

fn input(length: i32, kind: i32) -> Vec<u8> {
    let mut bytes = vec![0; length as usize];
    let chinese = "中".as_bytes();
    let mixed = "A中😀e\u{301}\0".as_bytes();
    for (index, byte) in bytes.iter_mut().enumerate() {
        *byte = match kind {
            0 | 3 => 65 + (index & 15) as u8,
            1 => chinese[index % chinese.len()],
            2 => mixed[index % mixed.len()],
            _ => index.wrapping_mul(73).wrapping_add(19) as u8,
        };
    }
    if kind == 3 && length > 0 { bytes[length as usize - 1] = 255; }
    bytes
}

#[unsafe(no_mangle)]
pub extern "C" fn scan(length: i32, kind: i32) -> i32 {
    if length < 0 { return -1; }
    let bytes = input(length, kind);
    match from_utf8(&bytes) {
        Ok(text) => text.chars().count() as i32,
        Err(error) => !(error.valid_up_to() as i32),
    }
}

#[unsafe(no_mangle)]
pub extern "C" fn sum(length: i32, kind: i32) -> i32 {
    if length < 0 { return -1; }
    let bytes = input(length, kind);
    match from_utf8(&bytes) {
        Ok(text) => text.chars().fold(0, |sum, scalar| (sum + scalar as i32) & 65535),
        Err(error) => !(error.valid_up_to() as i32),
    }
}

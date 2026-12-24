fn make(count: i32, kind: i32) -> String {
    let unicode = kind & 1 != 0;
    let mut bytes = vec![0; count as usize * if unicode { 4 } else { 1 }];
    for i in 0..count as usize {
        if unicode {
            let value = (i + kind as usize * 13) & 4095;
            bytes[i * 4] = 240;
            bytes[i * 4 + 1] = 144;
            bytes[i * 4 + 2] = 128 + (value >> 6) as u8;
            bytes[i * 4 + 3] = 128 + (value & 63) as u8;
        } else {
            bytes[i] = ((i * 73 + kind as usize * 19) & 127) as u8;
        }
    }
    String::from_utf8(bytes).unwrap()
}

fn hash(text: &str, mut value: i32) -> i32 {
    value = value.wrapping_mul(16777619) ^ text.len() as i32;
    for byte in text.bytes() { value = value.wrapping_mul(16777619) ^ byte as i32; }
    value
}

fn observe(text: &str, a: &str, b: &str) -> i32 { hash(b, hash(a, hash(text, 17))) & 2147483647 }

#[unsafe(no_mangle)]
pub extern "C" fn concat(count: i32, kind: i32) -> i32 {
    let a = make(count, kind);
    let b = make(count / 2, kind + 1);
    let result = [a.as_str(), b.as_str()].concat();
    observe(&result, &a, &b)
}

#[unsafe(no_mangle)]
pub extern "C" fn self_concat(count: i32, kind: i32) -> i32 {
    let a = make(count, kind);
    let result = [a.as_str(), a.as_str()].concat();
    observe(&result, &a, &a)
}

#[unsafe(no_mangle)]
pub extern "C" fn empty(count: i32, kind: i32) -> i32 {
    let a = make(count, kind);
    let result = if kind & 2 == 0 { ["", a.as_str()].concat() } else { [a.as_str(), ""].concat() };
    observe(&result, &a, "")
}

#[unsafe(no_mangle)]
pub extern "C" fn chain(count: i32, kind: i32) -> i32 {
    let a = make(count, kind);
    let intermediate = ["A", a.as_str()].concat();
    let result = [intermediate.as_str(), "\0中"].concat();
    observe(&result, &a, "")
}

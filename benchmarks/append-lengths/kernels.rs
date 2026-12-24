fn run(count: i32, length: i32) -> i32 {
    let mut bytes = vec![0; length as usize];
    for i in 0..length as usize { bytes[i] = (i % 90 + 32) as u8; }
    let suffix = String::from_utf8(bytes).unwrap();
    let mut text = String::new();
    for _ in 0..count { text.push_str(&suffix); }
    let mut hash: i32 = 17;
    for b in text.bytes() { hash = hash.wrapping_mul(16777619) ^ b as i32; }
    (hash ^ text.len() as i32) & 2147483647
}

#[unsafe(no_mangle)]
pub extern "C" fn append_length(count: i32, length: i32) -> i32 { run(count, length) }

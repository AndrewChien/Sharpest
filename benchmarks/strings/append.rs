fn piece(kind: i32) -> &'static str {
    match kind { 0 => "A", 1 => "中", 2 => "😀", _ => "e\u{301}\0" }
}

fn dynamic_piece(kind: i32) -> String {
    let source = piece(kind).as_bytes();
    let mut bytes = vec![0; source.len()];
    bytes.copy_from_slice(source);
    String::from_utf8(bytes).unwrap()
}

fn hash(text: &str) -> i32 {
    let mut result: i32 = 17;
    for byte in text.bytes() { result = result.wrapping_mul(16777619) ^ byte as i32; }
    (result ^ text.len() as i32) & 2147483647
}

#[unsafe(no_mangle)]
pub extern "C" fn append(count: i32, kind: i32) -> i32 {
    let mut text = String::new();
    let suffix = piece(kind);
    for _ in 0..count { text.push_str(suffix); }
    hash(&text)
}

#[unsafe(no_mangle)]
pub extern "C" fn concat_loop(count: i32, kind: i32) -> i32 {
    let mut text = String::new();
    let suffix = piece(kind);
    for _ in 0..count { text = [text.as_str(), suffix].concat(); }
    hash(&text)
}

#[unsafe(no_mangle)]
pub extern "C" fn self_append(count: i32, kind: i32) -> i32 {
    let mut text = dynamic_piece(kind);
    for _ in 0..count { text.extend_from_within(..); }
    hash(&text)
}

#[unsafe(no_mangle)]
pub extern "C" fn dynamic_append(count: i32, kind: i32) -> i32 {
    let mut text = dynamic_piece(kind);
    let suffix = piece(kind);
    for _ in 0..count { text.push_str(suffix); }
    hash(&text)
}

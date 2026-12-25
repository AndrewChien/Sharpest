#[repr(C)]
#[derive(Clone, Copy, PartialEq, Eq)]
struct FieldRange { start: i32, length: i32, quoted: bool, escaped: bool }

#[unsafe(no_mangle)]
pub extern "C" fn record_step(start: i32, length: i32, flags: i32, delta: i32) -> i32 {
    let original = FieldRange { start, length, quoted: flags & 1 != 0, escaped: flags & 2 != 0 };
    let updated = FieldRange { start: original.start.wrapping_add(delta), escaped: !original.escaped, ..original };
    let FieldRange { start: first, length: count, quoted, escaped } = updated;
    (first ^ count).wrapping_add(if quoted { 17 } else { 0 }).wrapping_add(if escaped { 31 } else { 0 })
}

#[unsafe(no_mangle)]
pub extern "C" fn record_equal(start: i32, length: i32, flags: i32, other_start: i32, other_length: i32, other_flags: i32) -> i32 {
    let first = FieldRange { start, length, quoted: flags & 1 != 0, escaped: flags & 2 != 0 };
    let second = FieldRange { start: other_start, length: other_length, quoted: other_flags & 1 != 0, escaped: other_flags & 2 != 0 };
    if first == second { 7 } else { 11 }
}

#[unsafe(no_mangle)]
pub extern "C" fn record_layout(index: i32) -> i32 {
    match index {
        0 => size_of::<FieldRange>() as i32,
        1 => align_of::<FieldRange>() as i32,
        2 => std::mem::offset_of!(FieldRange, start) as i32,
        3 => std::mem::offset_of!(FieldRange, length) as i32,
        4 => std::mem::offset_of!(FieldRange, quoted) as i32,
        5 => std::mem::offset_of!(FieldRange, escaped) as i32,
        _ => -1,
    }
}

#[repr(C)]
#[derive(Clone, Copy)]
struct ParseError { record: i32, line: i32, column: i32, code: i32, position: i32 }

#[unsafe(no_mangle)]
pub extern "C" fn nullable_select(present: i32, value: i32, fallback: i32) -> i32 {
    let item = if present != 0 { Some(value) } else { None };
    item.unwrap_or(fallback)
}

#[unsafe(no_mangle)]
pub extern "C" fn nullable_error(code: i32, position: i32, record: i32, line: i32) -> i32 {
    let error = if code == 0 { None } else { Some(ParseError { record, line, column: 3, code, position }) };
    match error { None => 0, Some(detail) => detail.record ^ detail.line ^ detail.column ^ detail.code ^ detail.position }
}

#[unsafe(no_mangle)]
pub extern "C" fn nullable_layout(index: i32) -> i32 {
    match index {
        0 => size_of::<Option<i32>>() as i32,
        1 => align_of::<Option<i32>>() as i32,
        2 => size_of::<Option<bool>>() as i32,
        3 => align_of::<Option<bool>>() as i32,
        4 => size_of::<Option<ParseError>>() as i32,
        5 => align_of::<Option<ParseError>>() as i32,
        _ => -1,
    }
}

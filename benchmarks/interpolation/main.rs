#[unsafe(no_mangle)]
pub extern "C" fn interpolate(value: i32, character: i32, present: i32, index: i32) -> i32 {
    let c = char::from_u32(character as u16 as u32).unwrap();
    // The text contract uses C#'s boolean spelling, independent of locale.
    let flag = if present != 0 { "True" } else { "False" };
    let text = format!("<{value}|{c}|{flag}|A中😀\0>");
    if index < 0 { text.len() as i32 } else { text.as_bytes()[index as usize] as i32 }
}

#[unsafe(no_mangle)]
pub extern "C" fn interpolation_empty() -> i32 {
    let value = "";
    let text = format!("{value}");
    text.len() as i32
}

#[unsafe(no_mangle)]
pub extern "C" fn interpolation_literal(index: i32) -> i32 {
    let text = "A{B}中";
    if index < 0 { text.len() as i32 } else { text.as_bytes()[index as usize] as i32 }
}

#[unsafe(no_mangle)]
pub extern "C" fn interpolation_layout(index: i32) -> i32 {
    match index { 0 => size_of::<String>() as i32, 1 => align_of::<String>() as i32, _ => -1 }
}

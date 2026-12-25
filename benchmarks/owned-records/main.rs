#[derive(PartialEq, Eq)]
struct NativeMessage { column: i32, value: String }

impl std::fmt::Display for NativeMessage {
    fn fmt(&self, output: &mut std::fmt::Formatter<'_>) -> std::fmt::Result {
        write!(output, "Error at Column {}: {}", self.column, self.value)
    }
}

#[unsafe(no_mangle)]
pub extern "C" fn record_value(column: i32) -> i32 {
    let message=NativeMessage {column,value:String::new()};
    message.column
}

#[unsafe(no_mangle)]
pub extern "C" fn record_format(column: i32,index: i32) -> i32 {
    let message=NativeMessage {column,value:format!("value={column}")};
    let text=message.to_string();
    if index<0 {text.len() as i32} else {text.as_bytes()[index as usize] as i32}
}

#[unsafe(no_mangle)]
pub extern "C" fn record_equal(left: i32,right: i32) -> i32 {
    let a=NativeMessage {column:left,value:format!("{left}")};
    let b=NativeMessage {column:right,value:format!("{right}")};
    (a==b && !a.value.is_empty() && !b.value.is_empty()) as i32
}

#[unsafe(no_mangle)]
pub extern "C" fn record_hash(column: i32) -> i32 {
    let message=NativeMessage {column,value:format!("A中😀\0:{column}")};
    // Match the specified record byte hash; Rust's default map hash is a different contract.
    let hash=message.value.bytes().fold(2166136261u32,|h,b|(h^b as u32).wrapping_mul(16777619));
    column.wrapping_mul(-1521134295).wrapping_add(hash as i32)
}

#[unsafe(no_mangle)]
pub extern "C" fn record_layout(index: i32) -> i32 {
    let value=NativeMessage {column:0,value:String::new()};
    let start=&value as *const _ as usize;
    match index {
        0=>size_of::<NativeMessage>() as i32,
        1=>align_of::<NativeMessage>() as i32,
        2=>(&value.column as *const _ as usize-start) as i32,
        3=>(&value.value as *const _ as usize-start) as i32,
        _=>-1
    }
}

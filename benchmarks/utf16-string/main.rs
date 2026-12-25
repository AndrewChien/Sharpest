use std::slice;

#[unsafe(no_mangle)]
pub unsafe extern "C" fn utf16_probe(data:*const u16,length:i32,selector:i32)->i32 {
    if length<0 || (length>0 && data.is_null()) {std::process::exit(70);}
    let source=if length==0 {&[][..]} else {unsafe {slice::from_raw_parts(data,length as usize)}};
    let input:Box<[u16]>=source.into();
    let copied:Box<[u16]>=input.as_ref().into();
    let adopted=input;
    let clone=copied.clone();
    let mut array=adopted;
    for c in &mut array {*c=c.wrapping_add(1);}
    let mut cursor=0;let mut result=-999;
    let mut observe=|value:i32| {if cursor==selector {result=value;}cursor+=1;};
    observe(copied.len() as i32);
    let span=copied.as_ref();
    for i in 0..copied.len() {observe(copied[i] as i32);observe(span[i] as i32);}
    observe(clone.len() as i32);for c in &clone {observe(*c as i32);}
    observe(array.len() as i32);for c in &array {observe(*c as i32);}
    let empty:Box<[u16]>=Box::default();observe(empty.len() as i32);
    if selector==-1 {cursor} else {result}
}

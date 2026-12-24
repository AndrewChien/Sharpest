use std::borrow::Cow;

#[unsafe(no_mangle)]
pub extern "C" fn construct4(packed:i32,length:i32,_unused:i32)->i32 {
    let mut bytes=vec![0;length as usize];
    for (i,byte) in bytes.iter_mut().enumerate() { *byte=(packed>>(8*i)) as u8; }
    match String::from_utf8(bytes) {
        Ok(text)=>(text.len()*8+text.chars().count()) as i32,
        Err(error)=>!(error.utf8_error().valid_up_to() as i32),
    }
}

#[unsafe(no_mangle)]
pub extern "C" fn scan(length:i32,kind:i32)->i32 {
    if length<0 { return -1; }
    let mut bytes=vec![0;length as usize];
    let chinese="中".as_bytes();
    let mixed="A中😀e\u{301}\0".as_bytes();
    for (i,byte) in bytes.iter_mut().enumerate() {
        *byte=match kind {
            0|3=>65+(i&15) as u8,
            1=>chinese[i%chinese.len()],
            2=>mixed[i%mixed.len()],
            _=>i.wrapping_mul(73).wrapping_add(19) as u8,
        };
    }
    if kind==3 && length>0 { bytes[length as usize-1]=255; }
    match String::from_utf8(bytes) {
        Ok(text)=>text.chars().count() as i32,
        Err(error)=>!(error.utf8_error().valid_up_to() as i32),
    }
}

#[unsafe(no_mangle)]
pub extern "C" fn equal(length:i32,kind:i32)->i32 {
    let mut left=vec![0;length as usize];
    let mut right=vec![0;length as usize];
    for i in 0..length as usize { left[i]=65+(i&15) as u8; right[i]=left[i]; }
    if kind&1!=0 && length>0 { right[length as usize-1]=90; }
    let a=String::from_utf8(left).unwrap();
    let b=String::from_utf8(right).unwrap();
    i32::from(a==b)
}

#[unsafe(no_mangle)]
pub extern "C" fn literal(kind:i32,_unused:i32)->i32 {
    let text=match kind {0=>"",1=>"中",2=>"A中😀e\u{301}\0",3=>"\0",_=>"é"};
    (text.len()*8+text.chars().count()) as i32
}

#[unsafe(no_mangle)]
pub extern "C" fn layout(kind:i32,_unused:i32)->i32 {
    match kind {
        0=>size_of::<String>() as i32,
        1=>size_of::<&str>() as i32,
        _=>size_of::<Cow<'static,str>>() as i32,
    }
}

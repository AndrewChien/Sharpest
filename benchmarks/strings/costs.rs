include!("main.rs");

#[unsafe(no_mangle)]
pub extern "C" fn prefix(prefix:i32,packed:i32,width:i32,suffix:i32,padding:i32)->i32 {
    let length=prefix+width+suffix;
    let mut bytes=vec![0;(padding+length+16) as usize];
    for (i,byte) in bytes.iter_mut().enumerate() { *byte=128+(i&63) as u8; }
    for i in 0..length { bytes[(padding+i) as usize]=65+(i&15) as u8; }
    for i in 0..width { bytes[(padding+prefix+i) as usize]=(packed>>(8*i)) as u8; }
    match std::str::from_utf8(&bytes[padding as usize..(padding+length) as usize]) {
        Ok(text)=>text.chars().count() as i32,
        Err(error)=>!(error.valid_up_to() as i32),
    }
}

#[unsafe(no_mangle)]
pub extern "C" fn construct(prefix:i32,packed:i32,width:i32,suffix:i32)->i32 {
    let mut bytes=vec![0;(prefix+width+suffix) as usize];
    for (i,byte) in bytes.iter_mut().enumerate() { *byte=65+(i&15) as u8; }
    for i in 0..width { bytes[(prefix+i) as usize]=(packed>>(8*i)) as u8; }
    match String::from_utf8(bytes) {
        Ok(text)=>(text.len()*8+text.chars().count()) as i32,
        Err(error)=>!(error.utf8_error().valid_up_to() as i32),
    }
}

#[unsafe(no_mangle)]
pub extern "C" fn compare(length:i32,kind:i32)->i32 {
    if length<0 { return -1; }
    let mut left=vec![0;length as usize];
    let mut right=vec![0;length as usize];
    for i in 0..length as usize { left[i]=65+(i&15) as u8; right[i]=left[i]; }
    if kind>0 && length>0 {
        let index=match kind {1=>length-1,2=>0,_=>length/2};
        right[index as usize]=90;
    }
    let a=String::from_utf8(left).unwrap();
    let b=String::from_utf8(right).unwrap();
    i32::from(a==b)
}

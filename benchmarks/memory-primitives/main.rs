#[unsafe(no_mangle)]
pub unsafe extern "C" fn fill(destination:*mut u8,value:i32,length:i32) {
    if length!=0 { unsafe { std::ptr::write_bytes(destination,value as u8,length as usize); } }
}

#[unsafe(no_mangle)]
pub unsafe extern "C" fn copy(destination:*mut u8,source:*const u8,length:i32) {
    if length!=0 { unsafe { std::ptr::copy_nonoverlapping(source,destination,length as usize); } }
}

#[unsafe(no_mangle)]
pub unsafe extern "C" fn r#move(destination:*mut u8,source:*const u8,length:i32) {
    if length!=0 { unsafe { std::ptr::copy(source,destination,length as usize); } }
}

#[unsafe(no_mangle)]
pub extern "C" fn source_fill(count:i32,value:i32)->i32 {
    if !(0..=262144).contains(&count) { return -1; }
    let mut bytes:Vec<u8>=(0..count+32).map(|i| (i*73+19) as u8).collect();
    bytes[16..16+count as usize].fill(value as u8);
    bytes.iter().enumerate().fold(0,|result,(i,byte)| (result+(i as i32+1)*i32::from(*byte))&65535)
}

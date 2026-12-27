fn array(length: i32, seed: i32) -> Box<[u16]> {
    assert!(length >= 0);
    let mut a=vec![0u16; length as usize].into_boxed_slice();
    for (i,v) in a.iter_mut().enumerate() { *v=seed.wrapping_add((i as i32).wrapping_mul(31)) as u16; }
    a
}
#[unsafe(no_mangle)]
pub extern "C" fn range(length: i32, seed: i32) -> i32 {
    let mut a=array(length,seed);
    let start=(length/3) as usize; let end=(length-length/4) as usize;
    let mut b=a[start..end].to_vec().into_boxed_slice();
    if length>0 { a[0]^=85; }
    if !b.is_empty() { b[0]^=170; }
    b.iter().fold(length+if length>0 { a[0] as i32 } else { 0 }, |r,&v| r.wrapping_mul(31)^v as i32)
}
#[unsafe(no_mangle)]
pub extern "C" fn list(length: i32, seed: i32) -> i32 {
    assert!(length>=0);
    let mut a=Vec::<u16>::with_capacity((length+7) as usize);
    for i in 0..length { a.push(seed.wrapping_add(i.wrapping_mul(31)) as u16); }
    let mut b=a.as_slice().to_vec().into_boxed_slice();
    if length>0 { a[0]^=85; }
    if !b.is_empty() { b[0]^=170; }
    b.iter().fold(length+if length>0 { a[0] as i32 } else { 0 }, |r,&v| r.wrapping_mul(31)^v as i32)
}
#[unsafe(no_mangle)]
pub extern "C" fn from_end(length: i32, seed: i32) -> i32 {
    let a=array(length,seed);
    let mut result=length;
    for i in 1..=length { result=result.wrapping_mul(31)^a[a.len()-i as usize] as i32; }
    result
}

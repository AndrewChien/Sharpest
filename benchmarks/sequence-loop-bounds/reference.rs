fn make(length: i32, seed: i32) -> Box<[u16]> {
    assert!(length>=0);
    let mut a=vec![0u16;length as usize].into_boxed_slice();
    for (i,v) in a.iter_mut().enumerate(){*v=seed.wrapping_add((i as i32).wrapping_mul(31)) as u16;}
    a
}
#[unsafe(no_mangle)]
pub extern "C" fn forward(length:i32,seed:i32)->i32 {
    let a=make(length,seed);let mut result=length;
    for i in 0..a.len(){result=result.wrapping_mul(31)^a[i] as i32;} result
}
#[unsafe(no_mangle)]
pub extern "C" fn reverse(length:i32,seed:i32)->i32 {
    let a=make(length,seed);let mut result=length;
    for i in (0..a.len()).rev(){result=result.wrapping_mul(31)^a[i] as i32;} result
}
#[unsafe(no_mangle)]
pub extern "C" fn countdown(length:i32,seed:i32)->i32 {
    let a=make(length,seed);let mut result=length;
    for i in (1..=a.len()).rev(){result=result.wrapping_mul(31)^a[a.len()-i] as i32;} result
}
#[unsafe(no_mangle)]
pub extern "C" fn span_reverse(length:i32,seed:i32)->i32 {
    let a=make(length,seed);let s=a.as_ref();let mut result=length;
    for i in 0..s.len(){result=result.wrapping_mul(31)^s[s.len()-(i+1)] as i32;} result
}
#[unsafe(no_mangle)]
pub extern "C" fn span_countdown(length:i32,seed:i32)->i32 {
    let a=make(length,seed);let s=a.as_ref();let mut result=length;
    for i in (1..=s.len()).rev(){result=result.wrapping_mul(31)^s[s.len()-i] as i32;} result
}
#[inline(never)]
fn read(s:&[u16],index:usize)->u16{s[index]}
#[unsafe(no_mangle)]
pub extern "C" fn control(length:i32,seed:i32)->i32 {
    let a=make(length,seed);let s=a.as_ref();let mut result=length;
    for i in 0..s.len(){result=result.wrapping_mul(31)^read(s,i) as i32;} result
}

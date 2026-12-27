struct Leaf { value: i32 }
#[inline(never)]
fn make(value: i32) -> Box<Leaf> { Box::new(Leaf { value }) }

#[unsafe(no_mangle)]
pub extern "C" fn inferred(a:i32,b:i32,flag:i32)->i32 { if flag!=0 { a } else { b } }
#[unsafe(no_mangle)]
pub extern "C" fn typed(a:i32,b:i32,_flag:i32)->i32 { a.wrapping_mul(31)^b }
#[unsafe(no_mangle)]
pub extern "C" fn discard(a:i32,_b:i32,_flag:i32)->i32 { a }
#[unsafe(no_mangle)]
pub extern "C" fn owned(a:i32,b:i32,flag:i32)->i32 { make(if flag!=0 {a} else {b}).value }
#[unsafe(no_mangle)]
pub extern "C" fn owned_discard(a:i32,b:i32,_flag:i32)->i32 { drop(make(a));b }

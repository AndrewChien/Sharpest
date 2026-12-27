#[repr(C)] #[derive(Clone,Copy)] struct Pair {tag:u8,flag:bool,x:i32}
#[unsafe(no_mangle)]
pub extern "C" fn ints(length:i32,seed:i32)->i32 {work_ints(length,seed,false)}
#[unsafe(no_mangle)]
pub extern "C" fn ints_loop(length:i32,seed:i32)->i32 {work_ints(length,seed,true)}
fn work_ints(length:i32,seed:i32,manual:bool)->i32{
    assert!(length>=0);let n=length as usize;
    let mut values=vec![0;n+2].into_boxed_slice();
    for(i,v)in values.iter_mut().enumerate(){*v=seed.wrapping_add((i as i32).wrapping_mul(31)) as i32;}
    let view=&mut values[1..n+1];
    if manual{for v in view{*v=seed.wrapping_mul(13).wrapping_add(7) as i32;}}else{view.fill(seed.wrapping_mul(13).wrapping_add(7) as i32);}
    fold_ints(&values,length)
}
#[inline(never)]
fn fold_ints(values:&[i32],mut result:i32)->i32{
    for v in values{result=result.wrapping_mul(31)^(*v as i32);}result
}
#[unsafe(no_mangle)]
pub extern "C" fn bytes(length:i32,seed:i32)->i32 {work_bytes(length,seed,false)}
#[unsafe(no_mangle)]
pub extern "C" fn bytes_loop(length:i32,seed:i32)->i32 {work_bytes(length,seed,true)}
fn work_bytes(length:i32,seed:i32,manual:bool)->i32{
    assert!(length>=0);let n=length as usize;
    let mut values=vec![0;n+2].into_boxed_slice();
    for(i,v)in values.iter_mut().enumerate(){*v=seed.wrapping_add((i as i32).wrapping_mul(31)) as u8;}
    let view=&mut values[1..n+1];
    if manual{for v in view{*v=seed.wrapping_mul(13).wrapping_add(7) as u8;}}else{view.fill(seed.wrapping_mul(13).wrapping_add(7) as u8);}
    fold_bytes(&values,length)
}
#[inline(never)]
fn fold_bytes(values:&[u8],mut result:i32)->i32{
    for v in values{result=result.wrapping_mul(31)^(*v as i32);}result
}
#[unsafe(no_mangle)]
pub extern "C" fn chars(length:i32,seed:i32)->i32 {work_chars(length,seed,false)}
#[unsafe(no_mangle)]
pub extern "C" fn chars_loop(length:i32,seed:i32)->i32 {work_chars(length,seed,true)}
fn work_chars(length:i32,seed:i32,manual:bool)->i32{
    assert!(length>=0);let n=length as usize;
    let mut values=vec![0;n+2].into_boxed_slice();
    for(i,v)in values.iter_mut().enumerate(){*v=seed.wrapping_add((i as i32).wrapping_mul(31)) as u16;}
    let view=&mut values[1..n+1];
    if manual{for v in view{*v=seed.wrapping_mul(13).wrapping_add(7) as u16;}}else{view.fill(seed.wrapping_mul(13).wrapping_add(7) as u16);}
    fold_chars(&values,length)
}
#[inline(never)]
fn fold_chars(values:&[u16],mut result:i32)->i32{
    for v in values{result=result.wrapping_mul(31)^(*v as i32);}result
}
#[unsafe(no_mangle)]
pub extern "C" fn pairs(length:i32,seed:i32)->i32 {work_pairs(length,seed,false)}
#[unsafe(no_mangle)]
pub extern "C" fn pairs_loop(length:i32,seed:i32)->i32 {work_pairs(length,seed,true)}
fn work_pairs(length:i32,seed:i32,manual:bool)->i32{
    assert!(length>=0);let n=length as usize;
    let mut values=vec![Pair{tag:0,flag:false,x:0};n+2].into_boxed_slice();
    for(i,v)in values.iter_mut().enumerate(){*v=Pair{tag:seed.wrapping_add((i as i32).wrapping_mul(31)) as u8,flag:seed.wrapping_add(i as i32)&1!=0,x:seed.wrapping_add((i as i32).wrapping_mul(17))};}
    let view=&mut values[1..n+1];
    if manual{for v in view{*v=Pair{tag:seed.wrapping_mul(13).wrapping_add(7) as u8,flag:seed&1!=0,x:seed^1515870810};}}else{view.fill(Pair{tag:seed.wrapping_mul(13).wrapping_add(7) as u8,flag:seed&1!=0,x:seed^1515870810});}
    fold_pairs(&values,length)
}
#[inline(never)]
fn fold_pairs(values:&[Pair],mut result:i32)->i32{
    for v in values{result=result.wrapping_mul(31)^v.tag as i32;result=result.wrapping_mul(31)^v.flag as i32;result=result.wrapping_mul(31)^v.x;}result
}
#[unsafe(no_mangle)]
pub extern "C" fn clear(length:i32,seed:i32)->i32 {work_clear(length,seed,false)}
#[unsafe(no_mangle)]
pub extern "C" fn clear_loop(length:i32,seed:i32)->i32 {work_clear(length,seed,true)}
fn work_clear(length:i32,seed:i32,manual:bool)->i32{
    assert!(length>=0);let n=length as usize;
    let mut values=vec![0;n+2].into_boxed_slice();
    for(i,v)in values.iter_mut().enumerate(){*v=seed.wrapping_add((i as i32).wrapping_mul(31)) as i32;}
    let view=&mut values[1..n+1];
    if manual{for v in view{*v=0;}}else{view.fill(0);}
    fold_clear(&values,length)
}
#[inline(never)]
fn fold_clear(values:&[i32],mut result:i32)->i32{
    for v in values{result=result.wrapping_mul(31)^(*v as i32);}result
}
#[unsafe(no_mangle)]
pub extern "C" fn nullable(length:i32,seed:i32)->i32 {work_nullable(length,seed,false)}
#[unsafe(no_mangle)]
pub extern "C" fn nullable_loop(length:i32,seed:i32)->i32 {work_nullable(length,seed,true)}
fn work_nullable(length:i32,seed:i32,manual:bool)->i32{
    assert!(length>=0);let n=length as usize;
    let mut values=vec![Some(false);n+2].into_boxed_slice();
    for(i,v)in values.iter_mut().enumerate(){*v=Some(seed.wrapping_add(i as i32)&1!=0);}
    let view=&mut values[1..n+1];
    if manual{for v in view{*v=None;}}else{view.fill(None);}
    fold_nullable(&values,length)
}
#[inline(never)]
fn fold_nullable(values:&[Option<bool>],mut result:i32)->i32{
    for v in values{result=result.wrapping_mul(31)^match v{Some(false)=>0,Some(true)=>1,None=>2};}result
}

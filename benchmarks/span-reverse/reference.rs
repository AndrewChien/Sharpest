#[repr(C)] #[derive(Clone,Copy)] struct Pair {tag:u8,flag:bool,x:i32}
#[unsafe(no_mangle)] pub extern "C" fn ints(length:i32,seed:i32)->i32{work_ints(length,seed,false)}
#[unsafe(no_mangle)] pub extern "C" fn ints_loop(length:i32,seed:i32)->i32{work_ints(length,seed,true)}
fn work_ints(length:i32,seed:i32,manual:bool)->i32{
    assert!(length>=0);let n=length as usize;
    let mut values:Box<[i32]>=(0..n+2).map(|i|seed.wrapping_add((i as i32).wrapping_mul(31))).collect::<Vec<_>>().into_boxed_slice();
    let view=&mut values[1..n+1];
    if manual{for i in 0..view.len()/2{view.swap(i,view.len()-1-i);}}else{view.reverse();}
    fold_ints(&values,length)
}
#[inline(never)] fn fold_ints(values:&[i32],mut result:i32)->i32{
    for value in values{result=result.wrapping_mul(31)^*value;}result
}
#[unsafe(no_mangle)] pub extern "C" fn bytes(length:i32,seed:i32)->i32{work_bytes(length,seed,false)}
#[unsafe(no_mangle)] pub extern "C" fn bytes_loop(length:i32,seed:i32)->i32{work_bytes(length,seed,true)}
fn work_bytes(length:i32,seed:i32,manual:bool)->i32{
    assert!(length>=0);let n=length as usize;
    let mut values:Box<[u8]>=(0..n+2).map(|i|seed.wrapping_add((i as i32).wrapping_mul(31)) as u8).collect::<Vec<_>>().into_boxed_slice();
    let view=&mut values[1..n+1];
    if manual{for i in 0..view.len()/2{view.swap(i,view.len()-1-i);}}else{view.reverse();}
    fold_bytes(&values,length)
}
#[inline(never)] fn fold_bytes(values:&[u8],mut result:i32)->i32{
    for value in values{result=result.wrapping_mul(31)^*value as i32;}result
}
#[unsafe(no_mangle)] pub extern "C" fn chars(length:i32,seed:i32)->i32{work_chars(length,seed,false)}
#[unsafe(no_mangle)] pub extern "C" fn chars_loop(length:i32,seed:i32)->i32{work_chars(length,seed,true)}
fn work_chars(length:i32,seed:i32,manual:bool)->i32{
    assert!(length>=0);let n=length as usize;
    let mut values:Box<[u16]>=(0..n+2).map(|i|seed.wrapping_add((i as i32).wrapping_mul(31)) as u16).collect::<Vec<_>>().into_boxed_slice();
    let view=&mut values[1..n+1];
    if manual{for i in 0..view.len()/2{view.swap(i,view.len()-1-i);}}else{view.reverse();}
    fold_chars(&values,length)
}
#[inline(never)] fn fold_chars(values:&[u16],mut result:i32)->i32{
    for value in values{result=result.wrapping_mul(31)^*value as i32;}result
}
#[unsafe(no_mangle)] pub extern "C" fn bools(length:i32,seed:i32)->i32{work_bools(length,seed,false)}
#[unsafe(no_mangle)] pub extern "C" fn bools_loop(length:i32,seed:i32)->i32{work_bools(length,seed,true)}
fn work_bools(length:i32,seed:i32,manual:bool)->i32{
    assert!(length>=0);let n=length as usize;
    let mut values:Box<[bool]>=(0..n+2).map(|i|seed.wrapping_add(i as i32)&1!=0).collect::<Vec<_>>().into_boxed_slice();
    let view=&mut values[1..n+1];
    if manual{for i in 0..view.len()/2{view.swap(i,view.len()-1-i);}}else{view.reverse();}
    fold_bools(&values,length)
}
#[inline(never)] fn fold_bools(values:&[bool],mut result:i32)->i32{
    for value in values{result=result.wrapping_mul(31)^i32::from(*value);}result
}
#[unsafe(no_mangle)] pub extern "C" fn pairs(length:i32,seed:i32)->i32{work_pairs(length,seed,false)}
#[unsafe(no_mangle)] pub extern "C" fn pairs_loop(length:i32,seed:i32)->i32{work_pairs(length,seed,true)}
fn work_pairs(length:i32,seed:i32,manual:bool)->i32{
    assert!(length>=0);let n=length as usize;
    let mut values:Box<[Pair]>=(0..n+2).map(|i|Pair{tag:seed.wrapping_add((i as i32).wrapping_mul(31)) as u8,flag:seed.wrapping_add(i as i32)&1!=0,x:seed.wrapping_add((i as i32).wrapping_mul(17))}).collect::<Vec<_>>().into_boxed_slice();
    let view=&mut values[1..n+1];
    if manual{for i in 0..view.len()/2{view.swap(i,view.len()-1-i);}}else{view.reverse();}
    fold_pairs(&values,length)
}
#[inline(never)] fn fold_pairs(values:&[Pair],mut result:i32)->i32{
    for value in values{result=result.wrapping_mul(31)^value.tag as i32;result=result.wrapping_mul(31)^i32::from(value.flag);result=result.wrapping_mul(31)^value.x;}result
}
#[unsafe(no_mangle)] pub extern "C" fn nullable(length:i32,seed:i32)->i32{work_nullable(length,seed,false)}
#[unsafe(no_mangle)] pub extern "C" fn nullable_loop(length:i32,seed:i32)->i32{work_nullable(length,seed,true)}
fn work_nullable(length:i32,seed:i32,manual:bool)->i32{
    assert!(length>=0);let n=length as usize;
    let mut values:Box<[Option<bool>]>=(0..n+2).map(|i|match seed.wrapping_add(i as i32)&3{0=>None,1=>Some(true),_=>Some(false)}).collect::<Vec<_>>().into_boxed_slice();
    let view=&mut values[1..n+1];
    if manual{for i in 0..view.len()/2{view.swap(i,view.len()-1-i);}}else{view.reverse();}
    fold_nullable(&values,length)
}
#[inline(never)] fn fold_nullable(values:&[Option<bool>],mut result:i32)->i32{
    for value in values{result=result.wrapping_mul(31)^value.map(i32::from).unwrap_or(-1);}result
}

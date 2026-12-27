#[repr(C)] #[derive(Clone,Copy)] struct Pair {tag:u8,flag:bool,x:i32}
#[unsafe(no_mangle)]
pub extern "C" fn ints(length:i32,seed:i32)->i32{
    if !(0..=257).contains(&length){return -193;}
    let mut values=[0;259];
    for(i,v)in values.iter_mut().enumerate(){*v=seed.wrapping_add((i as i32).wrapping_mul(31)) as i32;}
    values[1..length as usize+1].fill(seed.wrapping_mul(13).wrapping_add(7) as i32);
    fold_ints(&values,length)
}
#[inline(never)]
fn fold_ints(values:&[i32],mut result:i32)->i32{
    for v in values{result=result.wrapping_mul(31)^(*v as i32);}result
}
#[unsafe(no_mangle)]
pub extern "C" fn bytes(length:i32,seed:i32)->i32{
    if !(0..=257).contains(&length){return -193;}
    let mut values=[0;259];
    for(i,v)in values.iter_mut().enumerate(){*v=seed.wrapping_add((i as i32).wrapping_mul(31)) as u8;}
    values[1..length as usize+1].fill(seed.wrapping_mul(13).wrapping_add(7) as u8);
    fold_bytes(&values,length)
}
#[inline(never)]
fn fold_bytes(values:&[u8],mut result:i32)->i32{
    for v in values{result=result.wrapping_mul(31)^(*v as i32);}result
}
#[unsafe(no_mangle)]
pub extern "C" fn chars(length:i32,seed:i32)->i32{
    if !(0..=257).contains(&length){return -193;}
    let mut values=[0;259];
    for(i,v)in values.iter_mut().enumerate(){*v=seed.wrapping_add((i as i32).wrapping_mul(31)) as u16;}
    values[1..length as usize+1].fill(seed.wrapping_mul(13).wrapping_add(7) as u16);
    fold_chars(&values,length)
}
#[inline(never)]
fn fold_chars(values:&[u16],mut result:i32)->i32{
    for v in values{result=result.wrapping_mul(31)^(*v as i32);}result
}
#[unsafe(no_mangle)]
pub extern "C" fn pairs(length:i32,seed:i32)->i32{
    if !(0..=257).contains(&length){return -193;}
    let mut values=[Pair{tag:0,flag:false,x:0};259];
    for(i,v)in values.iter_mut().enumerate(){*v=Pair{tag:seed.wrapping_add((i as i32).wrapping_mul(31)) as u8,flag:seed.wrapping_add(i as i32)&1!=0,x:seed.wrapping_add((i as i32).wrapping_mul(17))};}
    values[1..length as usize+1].fill(Pair{tag:seed.wrapping_mul(13).wrapping_add(7) as u8,flag:seed&1!=0,x:seed^1515870810});
    fold_pairs(&values,length)
}
#[inline(never)]
fn fold_pairs(values:&[Pair],mut result:i32)->i32{
    for v in values{result=result.wrapping_mul(31)^(v.tag as i32);result=result.wrapping_mul(31)^(v.flag as i32);result=result.wrapping_mul(31)^v.x;}result
}
#[unsafe(no_mangle)]
pub extern "C" fn large(length:i32,seed:i32)->i32{
    if !(0..=257).contains(&length){return -193;}
    let mut values=[0;32769];
    for(i,v)in values.iter_mut().enumerate(){*v=seed.wrapping_add((i as i32).wrapping_mul(31)) as i32;}
    values[1..length as usize+1].fill(seed.wrapping_mul(13).wrapping_add(7) as i32);
    fold_large(&values,length)
}
#[inline(never)]
fn fold_large(values:&[i32],mut result:i32)->i32{
    for v in values{result=result.wrapping_mul(31)^(*v as i32);}result
}
#[unsafe(no_mangle)]
pub extern "C" fn heap(length:i32,seed:i32)->i32{
    if !(0..=257).contains(&length){return -193;}
    let mut values=vec![0;259].into_boxed_slice();
    for(i,v)in values.iter_mut().enumerate(){*v=seed.wrapping_add((i as i32).wrapping_mul(31)) as i32;}
    values[1..length as usize+1].fill(seed.wrapping_mul(13).wrapping_add(7) as i32);
    fold_heap(&values,length)
}
#[inline(never)]
fn fold_heap(values:&[i32],mut result:i32)->i32{
    for v in values{result=result.wrapping_mul(31)^(*v as i32);}result
}

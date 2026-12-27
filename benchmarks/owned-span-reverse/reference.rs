use std::mem::{align_of,size_of};
#[repr(C)] struct Entry {value:Box<i32>,code:i32}
const _:()={assert!(size_of::<Box<i32>>()==8);assert!(size_of::<Entry>()==16);assert!(align_of::<Entry>()==8);};

#[unsafe(no_mangle)] pub extern "C" fn leaves(length:i32,seed:i32)->i32{
    assert!(length>=0);let n=length as usize;
    let mut values:Box<[Box<i32>]>=(0..n+2).map(|i|Box::new(seed.wrapping_add((i as i32).wrapping_mul(31)))).collect::<Vec<_>>().into_boxed_slice();
    values[1..n+1].reverse();
    fold_leaves(&values,length)
}
#[inline(never)] fn fold_leaves(values:&[Box<i32>],mut result:i32)->i32{
    for value in values{result=result.wrapping_mul(31)^**value;}result
}

#[unsafe(no_mangle)] pub extern "C" fn entries(length:i32,seed:i32)->i32{
    assert!(length>=0);let n=length as usize;
    let mut values:Box<[Entry]>=(0..n+2).map(|i|Entry{value:Box::new(seed.wrapping_add((i as i32).wrapping_mul(31))),code:seed.wrapping_add((i as i32).wrapping_mul(17))}).collect::<Vec<_>>().into_boxed_slice();
    values[1..n+1].reverse();
    fold_entries(&values,length)
}
#[inline(never)] fn fold_entries(values:&[Entry],mut result:i32)->i32{
    for value in values{result=result.wrapping_mul(31)^*value.value;result=result.wrapping_mul(31)^value.code;}result
}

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
#[repr(C)] #[derive(Clone,Copy)] struct Tiny {first:bool,last:bool}
#[repr(C)] #[derive(Clone,Copy)] struct Padded {x:i32,tag:u8}
#[repr(C)] #[derive(Clone,Copy)] struct Nested {value:Pair}
#[repr(C)] #[derive(Clone,Copy)] struct Wide {a:Pair,b:Pair}
#[unsafe(no_mangle)]
pub extern "C" fn tiny(length:i32,seed:i32)->i32 {work_tiny(length,seed,false)}
#[unsafe(no_mangle)]
pub extern "C" fn tiny_loop(length:i32,seed:i32)->i32 {work_tiny(length,seed,true)}
fn work_tiny(length:i32,seed:i32,manual:bool)->i32{
    assert!(length>=0);let n=length as usize;
    let mut values=vec![Tiny{first:false,last:false};n+2].into_boxed_slice();
    for(i,v)in values.iter_mut().enumerate(){*v=Tiny{first:seed.wrapping_add(i as i32)&1!=0,last:(seed>>1).wrapping_add(i as i32)&1!=0};}
    let view=&mut values[1..n+1];
    if manual{for v in view{*v=Tiny{first:seed&1!=0,last:seed&2!=0};}}else{view.fill(Tiny{first:seed&1!=0,last:seed&2!=0});}
    fold_tiny(&values,length)
}
#[inline(never)]
fn fold_tiny(values:&[Tiny],mut result:i32)->i32{
    for v in values{result=result.wrapping_mul(31)^(v.first as i32);result=result.wrapping_mul(31)^(v.last as i32);}result
}
#[unsafe(no_mangle)]
pub extern "C" fn padded(length:i32,seed:i32)->i32 {work_padded(length,seed,false)}
#[unsafe(no_mangle)]
pub extern "C" fn padded_loop(length:i32,seed:i32)->i32 {work_padded(length,seed,true)}
fn work_padded(length:i32,seed:i32,manual:bool)->i32{
    assert!(length>=0);let n=length as usize;
    let mut values=vec![Padded{x:0,tag:0};n+2].into_boxed_slice();
    for(i,v)in values.iter_mut().enumerate(){*v=Padded{x:seed.wrapping_add((i as i32).wrapping_mul(17)),tag:seed.wrapping_add((i as i32).wrapping_mul(31)) as u8};}
    let view=&mut values[1..n+1];
    if manual{for v in view{*v=Padded{x:seed^1515870810,tag:seed.wrapping_mul(13).wrapping_add(7) as u8};}}else{view.fill(Padded{x:seed^1515870810,tag:seed.wrapping_mul(13).wrapping_add(7) as u8});}
    fold_padded(&values,length)
}
#[inline(never)]
fn fold_padded(values:&[Padded],mut result:i32)->i32{
    for v in values{result=result.wrapping_mul(31)^(v.x);result=result.wrapping_mul(31)^(v.tag as i32);}result
}
#[unsafe(no_mangle)]
pub extern "C" fn nested(length:i32,seed:i32)->i32 {work_nested(length,seed,false)}
#[unsafe(no_mangle)]
pub extern "C" fn nested_loop(length:i32,seed:i32)->i32 {work_nested(length,seed,true)}
fn work_nested(length:i32,seed:i32,manual:bool)->i32{
    assert!(length>=0);let n=length as usize;
    let mut values=vec![Nested{value:Pair{tag:0,flag:false,x:0}};n+2].into_boxed_slice();
    for(i,v)in values.iter_mut().enumerate(){*v=Nested{value:Pair{tag:seed.wrapping_add((i as i32).wrapping_mul(31)) as u8,flag:seed.wrapping_add(i as i32)&1!=0,x:seed.wrapping_add((i as i32).wrapping_mul(17))}};}
    let view=&mut values[1..n+1];
    if manual{for v in view{*v=Nested{value:Pair{tag:seed.wrapping_mul(13).wrapping_add(7) as u8,flag:seed&1!=0,x:seed^1515870810}};}}else{view.fill(Nested{value:Pair{tag:seed.wrapping_mul(13).wrapping_add(7) as u8,flag:seed&1!=0,x:seed^1515870810}});}
    fold_nested(&values,length)
}
#[inline(never)]
fn fold_nested(values:&[Nested],mut result:i32)->i32{
    for v in values{result=result.wrapping_mul(31)^(v.value.tag as i32);result=result.wrapping_mul(31)^(v.value.flag as i32);result=result.wrapping_mul(31)^(v.value.x);}result
}
#[unsafe(no_mangle)]
pub extern "C" fn wide(length:i32,seed:i32)->i32 {work_wide(length,seed,false)}
#[unsafe(no_mangle)]
pub extern "C" fn wide_loop(length:i32,seed:i32)->i32 {work_wide(length,seed,true)}
fn work_wide(length:i32,seed:i32,manual:bool)->i32{
    assert!(length>=0);let n=length as usize;
    let mut values=vec![Wide{a:Pair{tag:0,flag:false,x:0},b:Pair{tag:0,flag:false,x:0}};n+2].into_boxed_slice();
    for(i,v)in values.iter_mut().enumerate(){*v=Wide{a:Pair{tag:seed.wrapping_add((i as i32).wrapping_mul(31)) as u8,flag:seed.wrapping_add(i as i32)&1!=0,x:seed.wrapping_add((i as i32).wrapping_mul(17))},b:Pair{tag:seed.wrapping_add((i as i32).wrapping_mul(13)) as u8,flag:seed.wrapping_add(i as i32)&2!=0,x:seed.wrapping_add((i as i32).wrapping_mul(29))}};}
    let view=&mut values[1..n+1];
    if manual{for v in view{*v=Wide{a:Pair{tag:seed.wrapping_mul(13).wrapping_add(7) as u8,flag:seed&1!=0,x:seed^1515870810},b:Pair{tag:seed.wrapping_mul(13).wrapping_add(10) as u8,flag:seed&2!=0,x:seed^858993459}};}}else{view.fill(Wide{a:Pair{tag:seed.wrapping_mul(13).wrapping_add(7) as u8,flag:seed&1!=0,x:seed^1515870810},b:Pair{tag:seed.wrapping_mul(13).wrapping_add(10) as u8,flag:seed&2!=0,x:seed^858993459}});}
    fold_wide(&values,length)
}
#[inline(never)]
fn fold_wide(values:&[Wide],mut result:i32)->i32{
    for v in values{result=result.wrapping_mul(31)^(v.a.tag as i32);result=result.wrapping_mul(31)^(v.a.flag as i32);result=result.wrapping_mul(31)^(v.a.x);result=result.wrapping_mul(31)^(v.b.tag as i32);result=result.wrapping_mul(31)^(v.b.flag as i32);result=result.wrapping_mul(31)^(v.b.x);}result
}

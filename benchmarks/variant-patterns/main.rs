struct Numbers { first:i32,second:i32 }
struct Leaf { value:i32 }
struct Owner { child:Box<Leaf>,tag:i32 }
fn find(value:i32)->Option<i32> { if value&7==0 {None} else {Some((3*value+1)&65535)} }
fn make(value:i32)->Result<Numbers,i32> { if value&15==0 {Err(31)} else {Ok(Numbers {first:(3*value+1)&65535,second:(5*value+7)&65535})} }
fn own(value:i32)->Result<Owner,i32> { if value&7==0 {Err(31)} else {Ok(Owner {child:Box::new(Leaf {value:(3*value+1)&65535}),tag:value})} }
fn node(value:i32)->Result<Box<Leaf>,i32> { if value&7==0 {Err(value)} else {Ok(Box::new(Leaf {value:(3*value+1)&65535}))} }

#[unsafe(no_mangle)]
pub extern "C" fn scalar(rounds:i32,seed:i32)->i32 {
    if rounds<0 {return -1;}
    let mut total=0i32;
    for i in 0..rounds {
        total=total.wrapping_add(match find(seed.wrapping_add(i.wrapping_mul(17))&65535) {Some(value)=>value,None=>31});
    }
    total&65535
}

#[unsafe(no_mangle)]
pub extern "C" fn fields(rounds:i32,seed:i32)->i32 {
    if rounds<0 {return -1;}
    let mut total=0i32;
    for i in 0..rounds {
        total=total.wrapping_add(match make(seed.wrapping_add(i.wrapping_mul(17))&65535) {Ok(value)=>value.first+3*value.second,Err(error)=>error});
    }
    total&65535
}

#[unsafe(no_mangle)]
pub extern "C" fn guarded(rounds:i32,seed:i32)->i32 {
    if rounds<0 {return -1;}
    let mut total=0i32;
    for i in 0..rounds {
        total=total.wrapping_add(match own(seed.wrapping_add(i.wrapping_mul(17))&65535) {
            Ok(value) if value.child.value&1==0=>value.child.value+value.tag,
            Ok(value)=>value.child.value^value.tag,
            Err(error)=>error
        });
    }
    total&65535
}

#[unsafe(no_mangle)]
pub extern "C" fn retained(rounds:i32,seed:i32)->i32 {
    if rounds<0 {return -1;}
    let mut total=0i32;
    for i in 0..rounds {
        let value=seed.wrapping_add(i.wrapping_mul(17))&65535;
        let count=3+(value&7);
        let mut values=Vec::with_capacity(count as usize);
        for j in 0..count {
            let item=match node((value+13*j)&65535) {Ok(item)=>item,Err(error)=>Box::new(Leaf {value:error+7})};
            values.push(item);
        }
        for item in &values {total=total.wrapping_add(item.value);}
    }
    total&65535
}

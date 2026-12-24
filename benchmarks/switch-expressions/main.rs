struct Leaf { value:i32 }
struct Owner { child:Box<Leaf>, _tag:i32 }

#[unsafe(no_mangle)]
pub extern "C" fn dense(rounds:i32,seed:i32)->i32 {
    if rounds<0 { return -1; }
    let mut total=0i32;
    for i in 0..rounds {
        let value=seed.wrapping_add(i.wrapping_mul(17))&65535;
        let result=match value&7 { 0=>11, 1=>23, 2=>7, 3=>19, 4=>41, 5=>3, 6=>31, _=>13 };
        total=total.wrapping_add(result);
    }
    total&65535
}

#[unsafe(no_mangle)]
pub extern "C" fn ranges(rounds:i32,seed:i32)->i32 {
    if rounds<0 { return -1; }
    let mut total=0i32;
    for i in 0..rounds {
        let value=seed.wrapping_add(i.wrapping_mul(17))&65535;
        let result=match value {
            ..64 => value*3,
            128..512 => value^85,
            1024..=4095 => value+7,
            n if n&1==0 => n>>1,
            _ => value*5
        };
        total=total.wrapping_add(result);
    }
    total&65535
}

#[unsafe(no_mangle)]
pub extern "C" fn guarded(rounds:i32,seed:i32)->i32 {
    if rounds<0 { return -1; }
    let (mut total,mut marker)=(0i32,0i32);
    for i in 0..rounds {
        let value=seed.wrapping_add(i.wrapping_mul(17))&65535;
        let result=match value {
            ..4 if { marker+=1; marker>0 } => marker,
            n if { marker+=2; marker<0 } => n+1,
            _ => value+marker
        };
        total=total.wrapping_add(result);
        marker&=255;
    }
    total&65535
}

fn make(value:i32)->Result<Owner,i32> {
    match value {
        n if n&7==0 => Err(31),
        _ => Ok(Owner { child:Box::new(Leaf { value:(3*value+1)&65535 }), _tag:value })
    }
}

#[unsafe(no_mangle)]
pub extern "C" fn owned(rounds:i32,seed:i32)->i32 {
    if rounds<0 { return -1; }
    let mut total=0i32;
    for i in 0..rounds {
        let value=make(seed.wrapping_add(i.wrapping_mul(17))&65535);
        total=total.wrapping_add(match value { Ok(owner)=>owner.child.value, Err(error)=>error });
    }
    total&65535
}

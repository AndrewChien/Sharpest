struct Pair { x:i32,y:i32 }

fn visit(input:i32,depth:i32) -> Option<Pair> {
    if depth<=0 {
        if input&15==0 { return None; }
        return Some(Pair { x:(3*input+1)&65535,y:(5*input+7)&65535 });
    }
    let mut value=visit(input+1,depth-1)?;
    value.x=(value.x+input)&65535;
    Some(value)
}

#[unsafe(no_mangle)]
pub extern "C" fn recursive(rounds:i32,seed:i32) -> i32 {
    if rounds<0 { return -1; }
    let mut total=0i32;
    for i in 0..rounds {
        let input=seed.wrapping_add(17i32.wrapping_mul(i))&65535;
        total=total.wrapping_add(match visit(input,5+(input&3)) {
            Some(value)=>value.x+3*value.y,
            None=>31
        });
    }
    total&65535
}

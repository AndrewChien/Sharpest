// Open integer newtypes preserve Sharpest/C# unnamed enum values.
#[repr(transparent)]
struct State(i32);
#[repr(transparent)]
struct Mask(u8);

#[unsafe(no_mangle)]
pub extern "C" fn select(value:i32)->i32 {
    let state=State(value);
    match state.0 { 0=>11,1=>23,2=>7,_=>value^85 }
}

#[unsafe(no_mangle)]
pub extern "C" fn step(value:i32,delta:i32)->i32 {
    let mut state=Mask(value as u8);
    state.0=state.0.wrapping_add(delta as u8);
    state.0^=128;
    state.0 as i32
}

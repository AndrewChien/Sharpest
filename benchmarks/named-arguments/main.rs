fn mark(trace: &mut i32,value: i32)->i32 {*trace=trace.wrapping_mul(17).wrapping_add(value);value}
fn mix(first:i32,second:i32,third:i32)->i32 {first.wrapping_mul(31).wrapping_add(second.wrapping_mul(7)).wrapping_add(third)}
fn pick<T>(first:T,second:T,left:bool)->T {if left {first} else {second}}
fn swap<T>(first:&mut T,second:&mut T){std::mem::swap(first,second);}

#[unsafe(no_mangle)]
pub extern "C" fn order(a:i32,b:i32,c:i32)->i32 {
    let mut trace=0;
    let third=mark(&mut trace,a);let first=mark(&mut trace,b);let second=mark(&mut trace,c);
    mix(first,second,third)^trace
}
#[unsafe(no_mangle)]
pub extern "C" fn generic(a:i32,b:i32,c:i32)->i32 {pick(a,b,c!=0)}
#[unsafe(no_mangle)]
pub extern "C" fn reference(mut a:i32,mut b:i32,c:i32)->i32 {swap(&mut a,&mut b);a.wrapping_mul(31)^b^c}

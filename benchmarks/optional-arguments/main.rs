fn mark(trace:&mut i32,value:i32)->i32 {*trace=trace.wrapping_mul(17).wrapping_add(value);value}
fn mix(first:i32,second:i32,third:i32)->i32 {first.wrapping_mul(31).wrapping_add(second.wrapping_mul(7)).wrapping_add(third)}
fn pick<T>(value:T,take:bool,fallback:T)->T {if take {value} else {fallback}}
fn assign(target:&mut i32,value:i32,salt:i32){*target=value^salt;}
trait Map {fn read(&mut self,first:i32,second:i32)->i32;}
struct Mapper {bias:i32}
impl Map for Mapper {fn read(&mut self,first:i32,second:i32)->i32 {self.bias.wrapping_add(first.wrapping_mul(10)).wrapping_add(second)}}
fn apply<T:Map>(mut mapper:T,value:i32)->i32 {mapper.read(7,value)}

#[unsafe(no_mangle)]
pub extern "C" fn order(a:i32,b:i32,c:i32)->i32 {
    let mut trace=0;
    let third=mark(&mut trace,a);let first=mark(&mut trace,b);
    mix(first,7,third)^trace^c
}
#[unsafe(no_mangle)]
pub extern "C" fn generic(a:i32,b:i32,c:i32)->i32 {pick(a,c!=0,0)^b}
#[unsafe(no_mangle)]
pub extern "C" fn reference(mut a:i32,b:i32,c:i32)->i32 {assign(&mut a,b,7);a.wrapping_mul(31)^b^c}
#[unsafe(no_mangle)]
pub extern "C" fn contract(a:i32,b:i32,c:i32)->i32 {apply(Mapper{bias:a},b)^c}

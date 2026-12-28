struct Triple{first:i32,second:i32,third:i32}
impl Triple{
    fn new(first:i32,second:i32,third:i32)->Self{Self{first,second,third}}
    fn code(&self)->i32{self.first.wrapping_mul(31).wrapping_add(self.second.wrapping_mul(7)).wrapping_add(self.third)}
}
struct Value<T>{value:T}
impl<T> Value<T>{fn new(value:T,fallback:T,take:bool)->Self{Self{value:if take{value}else{fallback}}}}
struct Window<'a>{data:&'a [i32],offset:usize,tag:i32}
impl<'a> Window<'a>{
    fn new(data:&'a [i32],offset:usize,tag:i32)->Self{Self{data,offset,tag}}
    fn read(&self)->i32{self.data[self.offset]^self.tag}
}
#[derive(Default)]
struct Counter{value:i32}
impl Counter{fn new(n:i32,scale:i32)->Self{Self{value:n.wrapping_mul(scale)}}}
fn mark(trace:&mut i32,n:i32)->i32{*trace=trace.wrapping_mul(17).wrapping_add(n);n}

#[unsafe(no_mangle)]
pub extern "C" fn order(a:i32,b:i32,c:i32)->i32{
    let mut trace=0;let third=mark(&mut trace,a);let first=mark(&mut trace,b);
    Triple::new(first,7,third).code()^trace^c
}
#[unsafe(no_mangle)]
pub extern "C" fn generic(a:i32,b:i32,c:i32)->i32{Value::new(a,0,c!=0).value^b}
#[unsafe(no_mangle)]
pub extern "C" fn view(a:i32,b:i32,c:i32)->i32{let data=[a,b,c];Window::new(&data,1,7).read()^c}
#[unsafe(no_mangle)]
pub extern "C" fn defaults(a:i32,b:i32,c:i32)->i32{let zero=Counter::default();let value=Counter::new(b,3);zero.value.wrapping_add(value.value)^a.wrapping_add(c)}

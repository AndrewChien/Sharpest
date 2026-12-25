struct Node { value: i32 }
struct Pair { left: Box<Node>, right: Box<Node> }

fn pair(left: i32, right: i32) -> Pair {
    Pair { left: Box::new(Node { value: left }), right: Box::new(Node { value: right }) }
}

fn pick<'a>(a: &'a mut Pair, b: &'a mut Pair, first: bool) -> &'a mut Pair {
    if first { a } else { b }
}

#[unsafe(no_mangle)]
pub extern "C" fn fields(count: i32, seed: i32) -> i32 {
    let mut a=pair(seed&65535,3);
    let mut b=pair(5,7);
    for i in 0..count {
        let selected=pick(&mut a,&mut b,i&1==0);
        let next=(selected.left.value.wrapping_mul(17).wrapping_add(i))&65535;
        let old=std::mem::replace(&mut selected.left,Box::new(Node { value: next }));
        drop(old);
    }
    a.left.value^a.right.value^b.left.value^b.right.value
}

#[unsafe(no_mangle)]
pub extern "C" fn rebuild(count: i32, seed: i32) -> i32 {
    let mut a=pair(seed&65535,3);
    let mut b=pair(5,7);
    for i in 0..count {
        let selected=pick(&mut a,&mut b,i&1==0);
        let left=(selected.left.value.wrapping_mul(17).wrapping_add(i))&65535;
        let right=selected.right.value.wrapping_add(i).wrapping_add(3)&65535;
        let old=std::mem::replace(selected,pair(left,right));
        drop(old);
    }
    a.left.value^a.right.value^b.left.value^b.right.value
}

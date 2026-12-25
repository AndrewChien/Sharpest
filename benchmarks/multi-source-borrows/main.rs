#[repr(C)]
struct Coord { x: i32, y: i32 }
#[repr(C)]
struct Node { value: i32 }

fn select<'a>(a: &'a mut i32, b: &'a mut i32, choose: bool) -> &'a mut i32 {
    if choose { a } else { b }
}
fn field(p: &mut Coord, choose: bool) -> &mut i32 {
    if choose { &mut p.x } else { &mut p.y }
}
fn owned_source<'a>(a: &'a mut Box<Node>, b: &'a mut Box<Node>, choose: bool) -> &'a mut Box<Node> {
    if choose { a } else { b }
}

#[unsafe(no_mangle)]
pub extern "C" fn scalar(rounds: i32, seed: i32) -> i32 {
    let mut a = seed & 65535;
    let mut b = 3;
    for i in 0..rounds {
        let r = select(&mut a, &mut b, i & 1 == 0);
        *r = r.wrapping_mul(17).wrapping_add(i) & 65535;
    }
    a ^ b
}

#[unsafe(no_mangle)]
pub extern "C" fn fields(rounds: i32, seed: i32) -> i32 {
    let mut p = Coord { x: seed & 65535, y: 3 };
    for i in 0..rounds {
        let r = field(&mut p, i & 1 == 0);
        *r = r.wrapping_mul(17).wrapping_add(i) & 65535;
    }
    p.x ^ p.y
}

#[unsafe(no_mangle)]
pub extern "C" fn owned(rounds: i32, seed: i32) -> i32 {
    let mut a = Box::new(Node { value: seed & 65535 });
    let mut b = Box::new(Node { value: 3 });
    for i in 0..rounds {
        let r = owned_source(&mut a, &mut b, i & 1 == 0);
        r.value = r.value.wrapping_mul(17).wrapping_add(i) & 65535;
    }
    a.value ^ b.value
}

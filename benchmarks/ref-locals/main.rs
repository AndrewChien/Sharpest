#[repr(C)]
struct Coord { x: i32, y: i32 }
#[repr(C)]
struct Node { value: i32 }
#[repr(C)]
struct Owner { child: Box<Node>, tag: i32 }
#[repr(C)]
struct Holder { value: Owner }

#[unsafe(no_mangle)]
pub extern "C" fn scalar(rounds: i32, seed: i32) -> i32 {
    let mut value = seed & 65535;
    let alias = &mut value;
    for i in 0..rounds {
        let child = &mut *alias;
        *child = child.wrapping_mul(17).wrapping_add(i) & 65535;
    }
    let frozen = &*alias;
    *frozen
}

#[unsafe(no_mangle)]
pub extern "C" fn fields(rounds: i32, seed: i32) -> i32 {
    let mut value = Coord { x: seed & 65535, y: 3 };
    let alias = &mut value;
    for i in 0..rounds {
        let x = &mut alias.x;
        let y = &mut alias.y;
        let next = x.wrapping_add(*y).wrapping_add(i) & 65535;
        *x = next.wrapping_mul(17) & 65535;
        *y = next.wrapping_add(3) & 65535;
    }
    value.x ^ value.y
}

#[unsafe(no_mangle)]
pub extern "C" fn owned(rounds: i32, seed: i32) -> i32 {
    let mut holder = Box::new(Holder { value: Owner { child: Box::new(Node { value: seed & 65535 }), tag: 3 } });
    let alias = &mut holder.value;
    for i in 0..rounds {
        let x = &mut alias.child.value;
        let y = &mut alias.tag;
        let next = x.wrapping_add(*y).wrapping_add(i) & 65535;
        *x = next.wrapping_mul(17) & 65535;
        *y = next.wrapping_add(3) & 65535;
    }
    let frozen = &*alias;
    frozen.child.value ^ frozen.tag
}

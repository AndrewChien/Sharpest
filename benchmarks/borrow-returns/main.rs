#[repr(C)]
struct Coord { x: i32, y: i32 }
#[repr(C)]
struct Node { value: i32 }
#[repr(C)]
struct Owner { child: Box<Node>, tag: i32 }
#[repr(C)]
struct Holder { value: Owner }

fn identity(value: &mut i32) -> &mut i32 { value }
fn frozen_int(value: &i32, depth: i32) -> &i32 {
    if depth <= 0 { return value; }
    frozen_int(value, depth - 1)
}
fn x(value: &mut Coord) -> &mut i32 { &mut value.x }
fn y(value: &mut Coord) -> &mut i32 { &mut value.y }
fn get_owner(holder: &mut Box<Holder>) -> &mut Owner { &mut holder.value }
fn owned_x(holder: &mut Box<Holder>) -> &mut i32 { &mut get_owner(holder).child.value }
fn owned_y(holder: &mut Box<Holder>) -> &mut i32 { &mut holder.value.tag }
fn frozen_holder(holder: &Box<Holder>) -> &Box<Holder> { holder }

#[unsafe(no_mangle)]
pub extern "C" fn scalar(rounds: i32, seed: i32) -> i32 {
    let mut value = seed & 65535;
    for i in 0..rounds {
        let alias = identity(&mut value);
        *alias = alias.wrapping_mul(17).wrapping_add(i) & 65535;
    }
    let frozen = frozen_int(&value, 3);
    *frozen
}

#[unsafe(no_mangle)]
pub extern "C" fn fields(rounds: i32, seed: i32) -> i32 {
    let mut value = Coord { x: seed & 65535, y: 3 };
    for i in 0..rounds {
        let first = *x(&mut value);
        let second = *y(&mut value);
        let next = first.wrapping_add(second).wrapping_add(i) & 65535;
        *x(&mut value) = next.wrapping_mul(17) & 65535;
        *y(&mut value) = next.wrapping_add(3) & 65535;
    }
    value.x ^ value.y
}

#[unsafe(no_mangle)]
pub extern "C" fn owned(rounds: i32, seed: i32) -> i32 {
    let mut holder = Box::new(Holder { value: Owner { child: Box::new(Node { value: seed & 65535 }), tag: 3 } });
    for i in 0..rounds {
        let first = *owned_x(&mut holder);
        let second = *owned_y(&mut holder);
        let next = first.wrapping_add(second).wrapping_add(i) & 65535;
        *owned_x(&mut holder) = next.wrapping_mul(17) & 65535;
        *owned_y(&mut holder) = next.wrapping_add(3) & 65535;
    }
    let frozen = frozen_holder(&holder);
    frozen.value.child.value ^ frozen.value.tag
}

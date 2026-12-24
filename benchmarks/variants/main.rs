#[repr(C)]
struct Point { x: i32, y: i32 }
#[repr(C)]
struct Node { value: i32 }

fn make_flag(input: i32) -> Option<bool> {
    if input & 7 == 0 { None } else { Some(input & 1 != 0) }
}
fn maybe_owner(input: i32) -> Option<Owner> {
    if input & 15 == 0 { None }
    else { Some(Owner {
        child: Box::new(Node { value: input.wrapping_mul(3).wrapping_add(1) & 65535 }),
        tag: input.wrapping_mul(5).wrapping_add(7) & 65535,
    }) }
}
#[unsafe(no_mangle)]
pub extern "C" fn boolean(rounds: i32, seed: i32) -> i32 {
    if rounds < 0 { return -1; }
    let mut total: i32 = 0;
    for i in 0..rounds {
        total = total.wrapping_add(match make_flag(seed.wrapping_add(i.wrapping_mul(17)) & 65535) {
            None => 31, Some(false) => 7, Some(true) => 17,
        });
    }
    total & 65535
}
#[unsafe(no_mangle)]
pub extern "C" fn embedded(rounds: i32, seed: i32) -> i32 {
    if rounds < 0 { return -1; }
    let mut total: i32 = 0;
    for i in 0..rounds {
        total = total.wrapping_add(match maybe_owner(seed.wrapping_add(i.wrapping_mul(17)) & 65535) {
            None => 31, Some(owner) => owner.child.value.wrapping_add(3 * owner.tag),
        });
    }
    total & 65535
}

fn try_fold(input: i32) -> Option<i32> {
    if input & 7 == 0 { None }
    else { Some(input.wrapping_mul(3).wrapping_add(1) & 65535) }
}

fn try_point(input: i32) -> Option<Point> {
    if input & 15 == 0 { None }
    else { Some(Point {
        x: input.wrapping_mul(3).wrapping_add(1) & 65535,
        y: input.wrapping_mul(5).wrapping_add(7) & 65535,
    }) }
}

fn try_build(count: i32, fail_at: i32, base_value: i32) -> Result<Vec<Box<Node>>, i32> {
    let mut values = Vec::with_capacity(count as usize);
    for i in 0..count {
        if i == fail_at { return Err(31); }
        values.push(Box::new(Node { value: base_value.wrapping_add(17 * i) & 65535 }));
    }
    Ok(values)
}

#[unsafe(no_mangle)]
pub extern "C" fn scalar(rounds: i32, seed: i32) -> i32 {
    if rounds < 0 { return -1; }
    let mut total: i32 = 0;
    for i in 0..rounds {
        total = total.wrapping_add(try_fold(seed.wrapping_add(i.wrapping_mul(17)) & 65535).unwrap_or(31));
    }
    total & 65535
}

#[unsafe(no_mangle)]
pub extern "C" fn fields(rounds: i32, seed: i32) -> i32 {
    if rounds < 0 { return -1; }
    let mut total: i32 = 0;
    for i in 0..rounds {
        let value = match try_point(seed.wrapping_add(i.wrapping_mul(17)) & 65535) {
            Some(point) => point.x.wrapping_add(3 * point.y),
            None => 31,
        };
        total = total.wrapping_add(value);
    }
    total & 65535
}

#[unsafe(no_mangle)]
pub extern "C" fn owned(rounds: i32, seed: i32) -> i32 {
    if rounds < 0 { return -1; }
    let mut total: i32 = 0;
    for i in 0..rounds {
        let base_value = seed.wrapping_add(i);
        let count = 3 + (base_value & 7);
        let fail_at = (base_value >> 4) & 15;
        match try_build(count, fail_at, base_value) {
            Ok(values) => {
                for (j, node) in values.iter().enumerate() {
                    total = total.wrapping_add((j as i32 + 1).wrapping_mul(node.value));
                }
            },
            Err(error) => total = total.wrapping_add(error),
        }
    }
    total & 65535
}

#[repr(C)]
struct Owner { child: Box<Node>, tag: i32 }
#[repr(C)]
struct Flags { flag: bool, value: i32 }

fn make_node(input: i32) -> Option<Box<Node>> {
    if input & 7 == 0 { None }
    else { Some(Box::new(Node { value: input.wrapping_mul(3).wrapping_add(1) & 65535 })) }
}
fn make_owner(input: i32) -> Result<Owner, Box<Node>> {
    if input & 15 == 0 { Err(Box::new(Node { value: 31 })) }
    else { Ok(Owner {
        child: Box::new(Node { value: input.wrapping_mul(3).wrapping_add(1) & 65535 }),
        tag: input.wrapping_mul(5).wrapping_add(7) & 65535,
    }) }
}
#[unsafe(no_mangle)]
pub extern "C" fn niche(rounds: i32, seed: i32) -> i32 {
    if rounds < 0 { return -1; }
    let mut total: i32 = 0;
    for i in 0..rounds {
        let value = match make_node(seed.wrapping_add(i.wrapping_mul(17)) & 65535) {
            Some(node) => node.value, None => 31,
        };
        total = total.wrapping_add(value);
    }
    total & 65535
}
#[unsafe(no_mangle)]
pub extern "C" fn both(rounds: i32, seed: i32) -> i32 {
    if rounds < 0 { return -1; }
    let mut total: i32 = 0;
    for i in 0..rounds {
        let value = match make_owner(seed.wrapping_add(i.wrapping_mul(17)) & 65535) {
            Ok(owner) => owner.child.value.wrapping_add(3 * owner.tag),
            Err(node) => node.value,
        };
        total = total.wrapping_add(value);
    }
    total & 65535
}
#[cfg(layout_probe)]
fn main() {
    use std::mem::{size_of, align_of};
    macro_rules! layout {
        ($label:expr, $ty:ty) => { println!("{}: size={}, align={}", $label, size_of::<$ty>(), align_of::<$ty>()); };
    }
    layout!("Option<int>", Option<i32>);
    layout!("Option<bool>", Option<bool>);
    layout!("Option<Option<bool>>", Option<Option<bool>>);
    layout!("Option<Option<Node>>", Option<Option<Box<Node>>>);
    layout!("Option<Flags>", Option<Flags>);
    layout!("Result<Flags,int>", Result<Flags,i32>);
    layout!("Option<Result<Flags,int>>", Option<Result<Flags,i32>>);
    layout!("Option<Result<Node,Node>>", Option<Result<Box<Node>,Box<Node>>>);
    layout!("Result<Node,Owner>", Result<Box<Node>,Owner>);
    layout!("Option<Node>", Option<Box<Node>>);
    layout!("Option<Point>", Option<Point>);
    layout!("Option<Owner>", Option<Owner>);
    layout!("Result<Owner,Node>", Result<Owner,Box<Node>>);
    layout!("Result<List<Node>,int>", Result<Vec<Box<Node>>,i32>);
}

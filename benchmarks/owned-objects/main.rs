#[repr(C)]
pub struct Point { pub x: i32, pub y: i32 }
#[repr(C)]
pub struct Node { pub value: i32, pub flag: bool, pub point: Point }

#[repr(C)]
pub struct Leaf { pub value: i32 }
#[repr(C)]
pub struct Pair { pub left: Box<Leaf>, pub right: Box<Leaf>, pub tag: i32 }

#[repr(C)]
pub struct InlinePair { pub left: Box<Leaf>, pub right: Box<Leaf>, pub tag: i32 }

fn visit_split(left: &Leaf, right: &Leaf, depth: i32, salt: i32, tag: i32) -> i32 {
    if depth == 0 {
        return left.value.wrapping_add(right.value.wrapping_mul(3)).wrapping_add(salt).wrapping_add(tag) & 65535;
    }
    let first = visit_split(left, right, depth - 1, salt.wrapping_add(1), tag);
    let second = visit_split(left, right, depth - 1, salt.wrapping_add(3), tag);
    first.wrapping_mul(17).wrapping_add(second).wrapping_add(tag) & 65535
}

#[unsafe(no_mangle)]
pub extern "C" fn transfer_owned(rounds: i32, seed: i32) -> i32 {
    let mut checksum = seed & 65535;
    for step in 0..rounds {
        let mut current = InlinePair {
            left: Box::new(Leaf { value: checksum.wrapping_add(step) & 65535 }),
            right: Box::new(Leaf { value: checksum.wrapping_mul(3).wrapping_add(step) & 65535 }),
            tag: step & 7,
        };
        let before = visit_split(&current.left, &current.right, 5, step, current.tag);
        current.left = current.right;
        let retained = current.left;
        checksum = checksum.wrapping_add(before)
            .wrapping_add(visit_split(&retained, &retained, 5, step, current.tag)) & 65535;
    }
    checksum
}

#[unsafe(no_mangle)]
pub extern "C" fn partial_owned(rounds: i32, seed: i32) -> i32 {
    let mut checksum = seed & 65535;
    for step in 0..rounds {
        let current = InlinePair {
            left: Box::new(Leaf { value: checksum.wrapping_add(step) & 65535 }),
            right: Box::new(Leaf { value: checksum.wrapping_mul(3).wrapping_add(step) & 65535 }),
            tag: step & 7,
        };
        let left = current.left;
        checksum = checksum.wrapping_add(visit_split(&left, &current.right, 5, step, current.tag)) & 65535;
    }
    checksum
}

fn visit_inline(value: &InlinePair, depth: i32, salt: i32) -> i32 {
    if depth == 0 {
        return value.left.value.wrapping_add(value.right.value.wrapping_mul(3))
            .wrapping_add(salt).wrapping_add(value.tag) & 65535;
    }
    let first = visit_inline(value, depth - 1, salt.wrapping_add(1));
    let second = visit_inline(value, depth - 1, salt.wrapping_add(3));
    first.wrapping_mul(17).wrapping_add(second).wrapping_add(value.tag) & 65535
}

#[unsafe(no_mangle)]
pub extern "C" fn inline_owned(rounds: i32, seed: i32) -> i32 {
    let mut checksum = seed & 65535;
    for step in 0..rounds {
        let mut current = InlinePair {
            left: Box::new(Leaf { value: checksum.wrapping_add(step) & 65535 }),
            right: Box::new(Leaf { value: checksum.wrapping_mul(3).wrapping_add(step) & 65535 }),
            tag: step & 7,
        };
        current.left = Box::new(Leaf {
            value: current.left.value.wrapping_mul(17).wrapping_add(current.right.value).wrapping_add(5) & 65535,
        });
        checksum = checksum.wrapping_add(visit_inline(&current, 5, step)) & 65535;
    }
    checksum
}

fn visit_pair(value: &Pair, depth: i32, salt: i32) -> i32 {
    if depth == 0 {
        return value.left.value.wrapping_add(value.right.value.wrapping_mul(3))
            .wrapping_add(salt).wrapping_add(value.tag) & 65535;
    }
    let first = visit_pair(value, depth - 1, salt.wrapping_add(1));
    let second = visit_pair(value, depth - 1, salt.wrapping_add(3));
    first.wrapping_mul(17).wrapping_add(second).wrapping_add(value.tag) & 65535
}

#[unsafe(no_mangle)]
pub extern "C" fn nested(rounds: i32, seed: i32) -> i32 {
    let mut checksum = seed & 65535;
    for step in 0..rounds {
        let mut current = Box::new(Pair {
            left: Box::new(Leaf { value: checksum.wrapping_add(step) & 65535 }),
            right: Box::new(Leaf { value: checksum.wrapping_mul(3).wrapping_add(step) & 65535 }),
            tag: step & 7,
        });
        current.left = Box::new(Leaf {
            value: current.left.value.wrapping_mul(17).wrapping_add(current.right.value).wrapping_add(5) & 65535,
        });
        checksum = checksum.wrapping_add(visit_pair(&current, 5, step)) & 65535;
    }
    checksum
}

fn advance_borrowed(value: &mut Node, step: i32) {
    value.value = value.value.wrapping_mul(17).wrapping_add(value.point.y).wrapping_add(step) & 65535;
    value.point.x += if value.flag { 2 } else { 1 };
}

fn visit(value: &Node, depth: i32, salt: i32) -> i32 {
    if depth == 0 { return value.value.wrapping_add(salt) & 65535; }
    let first = visit(value, depth - 1, salt.wrapping_add(1));
    let second = visit(value, depth - 1, salt.wrapping_add(3));
    first.wrapping_mul(17).wrapping_add(second).wrapping_add(value.point.x) & 65535
}

#[unsafe(no_mangle)]
pub extern "C" fn borrowed(rounds: i32, seed: i32) -> i32 {
    let mut checksum = seed & 65535;
    for step in 0..rounds {
        let mut current = Box::new(Node {
            value: checksum.wrapping_add(step) & 65535, flag: (step & 1) == 0,
            point: Point { x: 3, y: 5 }
        });
        advance_borrowed(&mut current, step);
        checksum = (checksum.wrapping_add(visit(&current, 5, step)) ^ current.point.x) & 65535;
    }
    checksum
}

fn advance(mut value: Box<Node>, step: i32) -> Box<Node> {
    value.value = value.value.wrapping_mul(17).wrapping_add(value.point.y).wrapping_add(step) & 65535;
    value.point.x += if value.flag { 2 } else { 1 };
    value
}

#[unsafe(no_mangle)]
pub extern "C" fn owned(rounds: i32, seed: i32) -> i32 {
    let mut checksum = seed & 65535;
    for step in 0..rounds {
        let current = Box::new(Node {
            value: checksum.wrapping_add(step) & 65535, flag: (step & 1) == 0,
            point: Point { x: 3, y: 5 }
        });
        let moved = advance(current, step);
        checksum = ((checksum ^ moved.value) + moved.point.x) & 65535;
    }
    checksum
}

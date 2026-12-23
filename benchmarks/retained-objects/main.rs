#[repr(C)]
#[derive(Default)]
pub struct Leaf { pub a: i32, pub b: i32, pub c: i32, pub d: i32 }
#[repr(C)]
#[derive(Default)]
pub struct Block { pub a: Leaf, pub b: Leaf, pub c: Leaf, pub d: Leaf }
#[repr(C)]
#[derive(Default)]
pub struct Page { pub a: Block, pub b: Block, pub c: Block, pub d: Block }
#[repr(C)]
#[derive(Default)]
pub struct Buffer { pub a: Page, pub b: Page, pub c: Page, pub d: Page }
#[repr(C)]
pub struct Node { pub mark: i32, pub data: Buffer }

fn make(mark: i32, tag: i32) -> Box<Node> {
    let mut value = Box::new(Node { mark: mark & 65535, data: Buffer::default() });
    value.data.a.a.a.a = (mark ^ tag) & 65535;
    value.data.d.d.d.d = mark.wrapping_add(tag) & 65535;
    value
}

fn burn(value: &Node, rounds: i32, seed: i32) -> i32 {
    let mut checksum = seed & 65535;
    for step in 0..rounds {
        checksum = (checksum.wrapping_mul(17).wrapping_add(value.mark).wrapping_add(step) ^ value.data.d.d.d.d) & 65535;
    }
    checksum
}

fn walk(parent: &Node, depth: i32, rounds: i32, seed: i32) -> i32 {
    let current = make(seed.wrapping_add(parent.mark), depth);
    let child = if depth <= 0 { burn(&current, rounds, seed) }
        else { walk(&current, depth - 1, rounds, seed.wrapping_add(3)) };
    child.wrapping_add(parent.data.a.a.a.a.wrapping_mul(3)).wrapping_add(current.data.d.d.d.d) & 65535
}

#[unsafe(no_mangle)]
pub extern "C" fn retained(depth: i32, rounds: i32, seed: i32) -> i32 {
    let root = make(seed, 7);
    walk(&root, depth, rounds, seed)
}

#[unsafe(no_mangle)]
pub extern "C" fn empty(_depth: i32, _rounds: i32, seed: i32) -> i32 { seed & 65535 }

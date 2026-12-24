#[repr(C)]
#[derive(Clone, Copy)]
struct Node { left: i32, right: i32, value: i32 }

fn graph(count: i32, seed: i32) -> i32 {
    if count <= 0 { return seed & 65535; }
    let count_usize = count as usize;
    let mut nodes = Vec::with_capacity(count_usize);
    for i in 0..count {
        let left = (i * 17 + (seed & 65535)) % count;
        let right = (i * 31 + (seed & 65535)) % count;
        nodes.push(Node { left, right, value: i.wrapping_mul(13).wrapping_add(seed) & 65535 });
    }
    let mut checksum = seed & 65535;
    for node in &nodes {
        checksum = (checksum.wrapping_mul(17).wrapping_add(node.value)
            .wrapping_add(nodes[node.left as usize].value.wrapping_mul(3))
            .wrapping_add(nodes[node.right as usize].value.wrapping_mul(5))) & 65535;
    }
    checksum
}

#[unsafe(no_mangle)]
pub extern "C" fn shared_graph(count: i32, seed: i32) -> i32 { graph(count, seed) }

#[cfg(layout_probe)]
fn main() {
    println!("Node: size={}, align={}, offsets={}/{}/{}",
        std::mem::size_of::<Node>(), std::mem::align_of::<Node>(),
        std::mem::offset_of!(Node,left), std::mem::offset_of!(Node,right), std::mem::offset_of!(Node,value));
    println!("Vec<Node>: size={}, align={}", std::mem::size_of::<Vec<Node>>(), std::mem::align_of::<Vec<Node>>());
}

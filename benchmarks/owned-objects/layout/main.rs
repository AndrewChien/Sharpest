#[path = "../main.rs"]
mod kernels;
use kernels::{InlinePair, Leaf, Node, Pair, Point};

fn main() {
    println!("Point size={} align={} x={} y={}",
        size_of::<Point>(), align_of::<Point>(),
        std::mem::offset_of!(Point, x), std::mem::offset_of!(Point, y));
    println!("Node payload size={} align={} value={} flag={} point={}",
        size_of::<Node>(), align_of::<Node>(), std::mem::offset_of!(Node, value),
        std::mem::offset_of!(Node, flag), std::mem::offset_of!(Node, point));
    println!("Box<Node> handle size={} align={}", size_of::<Box<Node>>(), align_of::<Box<Node>>());
    println!("Leaf payload size={} align={} value={}",
        size_of::<Leaf>(), align_of::<Leaf>(), std::mem::offset_of!(Leaf, value));
    println!("Pair payload size={} align={} left={} right={} tag={}",
        size_of::<Pair>(), align_of::<Pair>(), std::mem::offset_of!(Pair, left),
        std::mem::offset_of!(Pair, right), std::mem::offset_of!(Pair, tag));
    println!("Box<Pair> handle size={} align={}", size_of::<Box<Pair>>(), align_of::<Box<Pair>>());
    println!("InlinePair size={} align={} left={} right={} tag={}",
        size_of::<InlinePair>(), align_of::<InlinePair>(), std::mem::offset_of!(InlinePair, left),
        std::mem::offset_of!(InlinePair, right), std::mem::offset_of!(InlinePair, tag));
}

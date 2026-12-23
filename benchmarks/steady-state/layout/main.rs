include!("../main.rs");

fn main() {
    use std::mem::{align_of, offset_of, size_of};
    println!("Point size={} align={} x={} y={}",
        size_of::<Point>(), align_of::<Point>(), offset_of!(Point, x), offset_of!(Point, y));
    println!("Particle size={} align={} position={} velocity={} weight={} active={}",
        size_of::<Particle>(), align_of::<Particle>(), offset_of!(Particle, position),
        offset_of!(Particle, velocity), offset_of!(Particle, weight), offset_of!(Particle, active));
}

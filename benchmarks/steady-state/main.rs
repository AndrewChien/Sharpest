#[derive(Clone, Copy)]
struct Point { x: i32, y: i32 }
#[derive(Clone, Copy)]
struct Particle { position: Point, velocity: Point, weight: i32, active: bool }

#[unsafe(no_mangle)]
pub extern "C" fn integer(rounds: i32, seed: i32) -> i32 {
    let mut value = (seed & 1023) + 1;
    let mut sum = 0;
    for i in 0..rounds {
        value = (value * 17 + i % 31) % 1009;
        sum = (sum + value) % 65521;
    }
    sum
}

fn advance(mut value: Particle, step: i32) -> Particle {
    value.position.x = (value.position.x + value.velocity.x + (step & 7)) & 65535;
    value.position.y = (value.position.y + value.velocity.y - (step & 3)) & 65535;
    value.weight = (value.weight + 1) & 31;
    if (step & 31) == 0 { value.active = !value.active; }
    value
}

#[unsafe(no_mangle)]
pub extern "C" fn structs(rounds: i32, seed: i32) -> i32 {
    let mut first = Particle {
        position: Point { x: seed & 65535, y: (seed >> 8) & 65535 },
        velocity: Point { x: 3, y: 5 }, weight: 7, active: true
    };
    let mut second = first;
    second.velocity.x = 11;
    let mut sum = 0;
    for i in 0..rounds {
        first = advance(first, i);
        second = advance(second, i + 1);
        if first.active { sum = (sum + first.position.x * first.weight) & 1073741823; }
        if second.active { sum = (sum ^ second.position.y) & 1073741823; }
    }
    sum ^ first.position.y ^ second.position.x
}

#[repr(C)]
struct Point { x: i32, y: i32 }
#[repr(C)]
struct Node { value: i32, tag: i32 }

fn read_int(value: &i32) -> i32 { *value }
fn set_int(value: &mut i32, next: i32) { *value = next; }
fn read_point(value: &Point) -> i32 { (value.x + value.y) & 65535 }
fn set_point(value: &mut Point, next: i32) {
    value.x = (next * 17) & 65535;
    value.y = (next + 3) & 65535;
}
fn read_node(value: &Node) -> i32 { (value.value + value.tag) & 65535 }
fn set_node(value: &mut Box<Node>, next: i32) {
    value.value = (next * 17) & 65535;
    value.tag = (next + 3) & 65535;
}

#[unsafe(no_mangle)]
pub extern "C" fn scalar(rounds: i32, seed: i32) -> i32 {
    let mut value = seed & 65535;
    for i in 0..rounds {
        let next = read_int(&value).wrapping_mul(17).wrapping_add(i) & 65535;
        set_int(&mut value, next);
    }
    value
}

#[unsafe(no_mangle)]
pub extern "C" fn copy(rounds: i32, seed: i32) -> i32 {
    let mut value = Point { x: seed & 65535, y: 3 };
    for i in 0..rounds {
        let next = read_point(&value).wrapping_add(i) & 65535;
        set_point(&mut value, next);
    }
    value.x ^ value.y
}

#[unsafe(no_mangle)]
pub extern "C" fn owned(rounds: i32, seed: i32) -> i32 {
    let mut value = Box::new(Node { value: seed & 65535, tag: 3 });
    for i in 0..rounds {
        let next = read_node(&value).wrapping_add(i) & 65535;
        set_node(&mut value, next);
    }
    value.value ^ value.tag
}

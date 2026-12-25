struct Node { value: i32 }

fn choose<'a>(a: &'a mut Box<Node>, b: &'a mut Box<Node>, first: bool) -> &'a mut Box<Node> {
    if first { a } else { b }
}

#[unsafe(no_mangle)]
pub extern "C" fn restore(count: i32, seed: i32) -> i32 {
    let mut a = Box::new(Node { value: seed & 65535 });
    let mut b = Box::new(Node { value: 3 });
    for i in 0..count {
        let selected = choose(&mut a, &mut b, i & 1 == 0);
        let next = selected.value.wrapping_mul(17).wrapping_add(i) & 65535;
        let old = std::mem::replace(selected, Box::new(Node { value: next }));
        drop(old);
    }
    a.value ^ b.value
}

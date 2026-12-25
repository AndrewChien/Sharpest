include!("main.rs");

#[unsafe(no_mangle)]
pub extern "C" fn retained(count: i32, seed: i32) -> i32 {
    if count <= 0 { return seed & 65535; }
    let mut a = Vec::with_capacity(count as usize);
    let mut b = Vec::with_capacity(count as usize);
    for i in 0..count {
        a.push(Box::new(Node { value: seed.wrapping_add(13 * i) & 65535 }));
        b.push(Box::new(Node { value: seed.wrapping_add(17 * i).wrapping_add(3) & 65535 }));
    }
    let mut sum = seed & 65535;
    for i in 0..count {
        let r = owned_source(&mut a[i as usize], &mut b[i as usize], i.wrapping_add(seed) & 1 == 0);
        r.value = r.value.wrapping_mul(17).wrapping_add(i) & 65535;
        sum = sum.wrapping_mul(17).wrapping_add(a[i as usize].value)
            .wrapping_add(3 * b[i as usize].value) & 65535;
    }
    sum
}

#[repr(C)]
struct Leaf { value: i32 }
#[repr(C)]
struct Owner { child: Box<Leaf>, tag: i32 }
#[repr(C)]
struct Bundle { left: Owner, right: Box<Leaf>, tag: i32 }
#[repr(C)]
struct Holder { value: Bundle, tag: i32 }

fn make(value: i32) -> Owner {
    Owner { child: Box::new(Leaf { value }), tag: value.wrapping_add(10) }
}

#[unsafe(no_mangle)]
pub extern "C" fn heap_embedded(seed: i32) -> i32 {
    let mut holder = Box::new(Holder {
        value: Bundle {
            left: make(seed), right: Box::new(Leaf { value: seed.wrapping_add(1) }), tag: seed.wrapping_add(2),
        }, tag: 3,
    });
    holder.value.left = make(seed.wrapping_add(7));
    let result = holder.value.left;
    result.child.value.wrapping_add(holder.value.right.value)
}

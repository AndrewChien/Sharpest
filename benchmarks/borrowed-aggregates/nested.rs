#[repr(C)]
#[derive(Clone, Copy)]
struct Part<'a> { values: &'a [i32], bias: i32 }

#[repr(C)]
#[derive(Clone, Copy)]
struct Pair<'a> { left: Part<'a>, right: Part<'a>, tag: i32 }

#[repr(C)]
#[derive(Clone, Copy)]
struct Envelope<'a> { content: Pair<'a> }

#[inline(never)]
fn pick(value: Envelope<'_>, first: bool) -> Part<'_> {
    if first { value.content.left } else { value.content.right }
}

#[unsafe(no_mangle)]
pub extern "C" fn read(key: i32, index: i32) -> i32 {
    let envelope = Envelope { content: Pair {
        left: Part { values: &[3, 5, 7, 9], bias: 1 },
        right: Part { values: &[11, 13, 17, 19], bias: 2 }, tag: 3,
    } };
    let selected = pick(envelope, key == 0);
    if index < 0 || index as usize >= selected.values.len() { return -1; }
    selected.values[index as usize].wrapping_add(selected.bias).wrapping_add(envelope.content.tag)
}

const _: () = {
    assert!(std::mem::size_of::<Part<'static>>() == 24);
    assert!(std::mem::size_of::<Pair<'static>>() == 56);
    assert!(std::mem::size_of::<Envelope<'static>>() == 56);
};

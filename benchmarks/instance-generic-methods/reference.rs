struct Selector { flag: i32 }
impl Selector {
    #[inline(never)]
    fn choose<T>(&self, first: T, second: T) -> T {
        if self.flag != 0 { first } else { second }
    }
}
#[derive(Default)]
struct Editor { calls: i32 }
impl Editor {
    #[inline(never)]
    fn swap<T>(&mut self, a: &mut T, b: &mut T) {
        std::mem::swap(a, b); self.calls = self.calls.wrapping_add(1);
    }
}
struct Slot<T> { value: T }
impl<T> Slot<T> {
    #[inline(never)]
    fn replace<U>(&mut self, next: T, _ignored: U) -> T {
        std::mem::replace(&mut self.value, next)
    }
}
struct DirectSlot { value: Box<[u16]> }
impl DirectSlot {
    #[inline(never)]
    fn replace(&mut self, next: Box<[u16]>, _ignored: i32) -> Box<[u16]> {
        std::mem::replace(&mut self.value, next)
    }
}
struct Leaf { value: i32 }

#[unsafe(no_mangle)]
pub extern "C" fn choose(a: i32, b: i32, flag: i32) -> i32 {
    Selector { flag }.choose(a, b)
}
#[unsafe(no_mangle)]
pub extern "C" fn pack(a: i32, b: i32, flag: i32) -> i32 {
    let selector = Selector { flag };
    ((selector.choose(a as u8, b as u8) as i32) << 16) ^ selector.choose(a as u16, b as u16) as i32
}
#[unsafe(no_mangle)]
pub extern "C" fn swapped(mut a: i32, mut b: i32, _ignored: i32) -> i32 {
    let mut editor = Editor::default(); editor.swap(&mut a, &mut b);
    a.wrapping_shl(16) ^ b ^ editor.calls
}
#[unsafe(no_mangle)]
pub extern "C" fn owned(a: i32, b: i32, flag: i32) -> i32 {
    let first = Box::new(Leaf { value: a }); let second = Box::new(Leaf { value: b });
    Selector { flag }.choose(first, second).value
}
#[unsafe(no_mangle)]
pub extern "C" fn buffer(length: i32, seed: i32) -> i32 {
    assert!(length >= 0);
    let mut slot = Slot { value: vec![0u16; length as usize].into_boxed_slice() };
    for (i, unit) in slot.value.iter_mut().enumerate() { *unit = seed.wrapping_add((i as i32).wrapping_mul(31)) as u16; }
    let previous = slot.replace(vec![0u16; length as usize].into_boxed_slice(), true);
    for (i, unit) in slot.value.iter_mut().enumerate() { *unit = seed.wrapping_add((i as i32).wrapping_mul(17)) as u16; }
    previous.iter().zip(slot.value.iter()).fold(length, |result, (&a, &b)| result.wrapping_mul(31) ^ a as i32 ^ b as i32)
}
#[unsafe(no_mangle)]
pub extern "C" fn direct(length: i32, seed: i32) -> i32 {
    assert!(length >= 0);
    let mut slot = DirectSlot { value: vec![0u16; length as usize].into_boxed_slice() };
    for (i, unit) in slot.value.iter_mut().enumerate() { *unit = seed.wrapping_add((i as i32).wrapping_mul(31)) as u16; }
    let previous = slot.replace(vec![0u16; length as usize].into_boxed_slice(), 1);
    for (i, unit) in slot.value.iter_mut().enumerate() { *unit = seed.wrapping_add((i as i32).wrapping_mul(17)) as u16; }
    previous.iter().zip(slot.value.iter()).fold(length, |result, (&a, &b)| result.wrapping_mul(31) ^ a as i32 ^ b as i32)
}

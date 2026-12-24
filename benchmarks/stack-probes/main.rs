use std::mem::MaybeUninit;

#[repr(C, align(16))]
struct Buffer { bytes: [u8; 262144] }

#[link(name = "kernel32")]
unsafe extern "system" {
    fn GetSystemTimeAsFileTime(value: *mut u8);
}

#[unsafe(no_mangle)]
#[inline(never)]
pub unsafe extern "C" fn probe(seed: i32, a: i32, b: i32, c: i32, d: i32, e: i32) -> i32 {
    let mut buffer = MaybeUninit::<Buffer>::uninit();
    let pointer = buffer.as_mut_ptr().cast::<u8>();
    unsafe {
        pointer.add(131072).cast::<i32>().write(7);
        pointer.add(262140).cast::<i32>().write(seed);
        GetSystemTimeAsFileTime(pointer);
        pointer.add(262140).cast::<i32>().read()
            .wrapping_add(pointer.add(131072).cast::<i32>().read())
            .wrapping_add(a.wrapping_mul(3)).wrapping_add(b.wrapping_mul(5))
            .wrapping_add(c.wrapping_mul(7)).wrapping_add(d.wrapping_mul(11))
            .wrapping_add(e.wrapping_mul(13))
    }
}

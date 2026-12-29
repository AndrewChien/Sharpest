// Keep the export-reuse reference and add an ordinary-function reference.
#[cfg(not(internal_kernels))]
include!("kernels.rs");
#[cfg(not(internal_kernels))]
use crate as scan;
#[cfg(internal_kernels)]
mod scan { include!("internal-kernels.rs"); }

#[cfg(internal_kernels)]
macro_rules! scalar {
    ($name:ident) => {
        #[unsafe(no_mangle)]
        pub extern "C" fn $name(length:i32,seed:i32)->i32 { scan::$name(length,seed) }
    }
}
#[cfg(internal_kernels)] scalar!(forward);
#[cfg(internal_kernels)] scalar!(reverse);
#[cfg(internal_kernels)] scalar!(countdown);
#[cfg(internal_kernels)] scalar!(span_reverse);
#[cfg(internal_kernels)] scalar!(span_countdown);
#[cfg(internal_kernels)] scalar!(control);

unsafe fn output<'a>(data: *mut i32, count: i32) -> &'a mut [i32] {
    let start = data as usize;
    if count < 0 || (count != 0 && data.is_null()) || start % 4 != 0 ||
        start.checked_add((count as u32 as usize) * 4).is_none() { std::process::exit(70); }
    if count == 0 { &mut [] } else { unsafe { std::slice::from_raw_parts_mut(data,count as usize) } }
}

macro_rules! batch {
    ($name:ident, $scalar:ident) => {
        #[unsafe(no_mangle)]
        pub unsafe extern "C" fn $name(length:i32,seed:i32,data:*mut i32,count:i32) {
            for slot in unsafe { output(data,count) } { *slot=scan::$scalar(length,seed); }
        }
    }
}
batch!(forward_batch,forward);
batch!(reverse_batch,reverse);
batch!(countdown_batch,countdown);
batch!(span_reverse_batch,span_reverse);
batch!(span_countdown_batch,span_countdown);
batch!(control_batch,control);

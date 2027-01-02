// Each pointer addresses one properly aligned i32 for this synchronous call.
// input is read-only; total and previous are disjoint writable locations.
#[no_mangle]
pub unsafe extern "C" fn accumulate(input: *const i32, total: *mut i32, previous: *mut i32) {
    previous.write(*total);
    *total += *input;
}

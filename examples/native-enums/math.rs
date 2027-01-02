// WireState has an open u16 value domain; the C ABI carries its integer bits.
#[no_mangle]
pub extern "C" fn next_state(value: u16) -> u16 {
    if value == 1 { 2 } else { 60000 }
}

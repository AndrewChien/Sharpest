use std::ptr;

#[repr(C)]
#[derive(Clone, Copy)]
pub struct Header {
    version: u8,
    kind: u16,
    count: u32,
}

#[repr(C)]
#[derive(Clone, Copy)]
pub struct Packet {
    header: Header,
    reading: f64,
    stamp: i64,
    unit: u16,
}

fn empty() -> Packet {
    Packet { header: Header { version: 0, kind: 0, count: 0 }, reading: 0.0, stamp: 0, unit: 0 }
}

#[no_mangle]
pub unsafe extern "C" fn exchange(input: *const Packet, target: *mut Packet, previous: *mut Packet) {
    previous.write(target.read());
    target.write(input.read());
}

#[no_mangle]
pub unsafe extern "C" fn write_packet(output: *mut Packet) {
    output.write(Packet {
        header: Header { version: 0x81, kind: 60000, count: 4000000000 },
        reading: f64::from_bits(0x7ff8123456789abc),
        stamp: 5000000000,
        unit: 0xd800,
    });
}

#[no_mangle]
pub unsafe extern "C" fn copy_packets(source: *const Packet, length: i32, destination: *mut Packet,
    capacity: i32, last: *mut Packet) -> i32 {
    last.write(empty());
    if capacity < length { return 0; }
    for i in 0..length as usize {
        let value = source.add(i).read();
        destination.add(i).write(value);
        last.write(value);
    }
    length
}

#[no_mangle]
pub unsafe extern "C" fn local_alias(stamp: *const i64, header: *const Header, value: *const Packet,
    kind: *const u16) -> i32 {
    (stamp == ptr::addr_of!((*value).stamp) && header == ptr::addr_of!((*value).header)
        && kind == ptr::addr_of!((*value).header.kind) && *stamp == 5000000000 && *kind == 60000) as i32
}

#[no_mangle]
pub unsafe extern "C" fn view_alias(first: *const Packet, length: i32, stamp: *const i64,
    header: *const Header, second: *const Packet, count: i32, value: *const Packet, kind: *const u16) -> i32 {
    (length == 2 && count == 1 && first.add(1) == second && second == value
        && local_alias(stamp, header, value, kind) == 1) as i32
}

#[no_mangle]
pub unsafe extern "C" fn mixed(seed: i32, input: *const Packet, scale: f32, destination: *mut Packet,
    capacity: i32, numbers: *const i32, count: i32, previous: *mut Packet, total: *mut f64,
    marker: *mut u8) -> f64 {
    assert!(capacity > 0 && count > 0);
    previous.write(destination.read());
    destination.write(input.read());
    *total += seed as f64 + (*input).reading * scale as f64 + *numbers as f64;
    marker.write(count as u8);
    *total
}

#[no_mangle]
pub unsafe extern "C" fn set_stamp(value: *mut Packet, stamp: i64) {
    (*value).stamp = stamp;
}

#[repr(C)]
#[derive(Clone, Copy)]
pub struct Tiny { pub reading: f32 }
#[repr(C)]
#[derive(Clone, Copy)]
pub struct Header { pub version: u8, pub kind: u16 }
#[repr(C)]
#[derive(Clone, Copy)]
pub struct Packet { pub header: Header, pub reading: f64, pub stamp: i64, pub unit: u16 }

#[no_mangle]
pub extern "C" fn echo_tiny(value: Tiny) -> Tiny { value }
#[no_mangle]
pub extern "C" fn echo_packet(value: Packet) -> Packet { value }
#[no_mangle]
pub extern "C" fn make_packet() -> Packet {
    Packet { header: Header { version: 0x81, kind: 60000 }, reading: -0.0, stamp: -5000000000, unit: 0xd800 }
}
#[no_mangle]
pub extern "C" fn consume(value: Packet) { assert_eq!(value.header.kind, 60000); }
#[no_mangle]
pub extern "C" fn stamp(value: Packet) -> i64 { value.stamp }
#[no_mangle]
pub unsafe extern "C" fn mix(first: i32, second: f32, tiny: Tiny, fourth: f64, value: Packet,
    values: *const i32, length: i32, target: *mut Packet, previous: *mut Tiny) -> Packet {
    assert_eq!((first, second, fourth, length), (17, 2.5, -3.25, 2));
    assert_eq!(tiny.reading.to_bits(), 0x7fc12345);
    assert_eq!(value.stamp, -5000000000);
    (*target).stamp = (*values as i64) + (*values.add(1) as i64);
    previous.write(tiny);
    value
}

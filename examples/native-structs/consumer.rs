use std::mem::{align_of, offset_of, size_of};
use std::ptr;

#[repr(C)]
#[derive(Clone, Copy, Debug, PartialEq)]
struct Header {
    version: u8,
    kind: u16,
    count: u32,
}

#[repr(C)]
#[derive(Clone, Copy)]
struct Packet {
    header: Header,
    reading: f64,
    stamp: i64,
    unit: u16,
}

#[repr(C)]
#[derive(Clone, Copy)]
struct Bytes {
    first: u8,
    last: u8,
}

#[repr(C)]
#[derive(Clone, Copy)]
struct Small {
    tag: u8,
    value: u16,
    tail: u8,
}

#[link(name = "native_structs")]
extern "C" {
    fn exchange(input: *const Packet, target: *mut Packet, previous: *mut Packet);
    fn copy(source: *const Packet, length: i32, destination: *mut Packet, capacity: i32, last: *mut Packet) -> i32;
    fn shared(packet: *const Packet, stamp: *const i64, values: *const Packet, length: i32) -> i64;
    fn narrow(stamp: *const i64, target: *mut Packet);
    fn write(first: *mut Bytes, second: *mut Small);
    fn packet_size() -> i32;
}

fn packet(stamp: i64, bits: u64) -> Packet {
    Packet {
        header: Header { version: 0x81, kind: 60000, count: 4000000000 },
        reading: f64::from_bits(bits),
        stamp,
        unit: 0xd800,
    }
}

fn equal(actual: &Packet, expected: &Packet) {
    assert_eq!(actual.header, expected.header);
    assert_eq!(actual.reading.to_bits(), expected.reading.to_bits());
    assert_eq!(actual.stamp, expected.stamp);
    assert_eq!(actual.unit, expected.unit);
}

fn main() {
    unsafe {
        let mode = std::env::args().nth(1).unwrap_or_default();
        if !mode.is_empty() {
            let mut values = [packet(1, 0), packet(2, 0)];
            let p = values.as_mut_ptr();
            let q = p.add(1);
            let mut previous = packet(0, 0);
            match mode.as_str() {
                "null-in" => exchange(ptr::null(), p, &mut previous),
                "null-ref" => exchange(p, ptr::null_mut(), &mut previous),
                "null-out" => exchange(p, q, ptr::null_mut()),
                "unaligned-in" => exchange((p as *const u8).add(1) as *const Packet, q, &mut previous),
                "unaligned-ref" => exchange(p, (q as *mut u8).add(1) as *mut Packet, &mut previous),
                "unaligned-out" => exchange(p, q, (q as *mut u8).add(1) as *mut Packet),
                "ref-in" => exchange(p, p, &mut previous),
                "nested-overlap" => narrow(ptr::addr_of!((*p).stamp), p),
                "view-overlap" => { copy(p, 1, (p as *mut u8).add(8) as *mut Packet, 1, &mut previous); }
                "wrap-ref" => exchange(p, (usize::MAX - 31) as *mut Packet, &mut previous),
                "wrap-view" => { copy((usize::MAX - 31) as *const Packet, 2, ptr::null_mut(), 0, &mut previous); }
                "late-null-out" => exchange(8 as *const Packet, 48 as *mut Packet, ptr::null_mut()),
                _ => panic!("unknown test"),
            }
            panic!("invalid call returned");
        }

        assert_eq!((size_of::<Header>(), align_of::<Header>()), (8, 4));
        assert_eq!((offset_of!(Header, kind), offset_of!(Header, count)), (2, 4));
        assert_eq!((size_of::<Packet>(), align_of::<Packet>()), (32, 8));
        assert_eq!((offset_of!(Packet, reading), offset_of!(Packet, stamp), offset_of!(Packet, unit)), (8, 16, 24));
        assert_eq!((size_of::<Bytes>(), align_of::<Bytes>()), (2, 1));
        assert_eq!((size_of::<Small>(), align_of::<Small>()), (6, 2));
        assert_eq!(packet_size(), 32);

        let input = packet(5000000000, 0x7ff8123456789abc);
        let old = packet(-5000000000, 0x8000000000000000);
        let mut target = old;
        let mut previous = packet(0, 0);
        exchange(&input, &mut target, &mut previous);
        equal(&target, &input);
        equal(&previous, &old);

        // Output copyback occurs after direct ref writes.
        target = old;
        let p = &mut target as *mut Packet;
        exchange(&input, p, p);
        equal(&target, &old);

        let source = [input, old];
        let sentinel = packet(123, 0);
        let mut destination = [sentinel; 4];
        let mut last = sentinel;
        assert_eq!(copy(source.as_ptr(), 2, destination.as_mut_ptr().add(1), 2, &mut last), 2);
        equal(&destination[0], &sentinel);
        equal(&destination[1], &input);
        equal(&destination[2], &old);
        equal(&destination[3], &sentinel);
        equal(&last, &old);
        assert_eq!(copy(source.as_ptr(), 2, destination.as_mut_ptr(), 1, &mut last), 0);
        equal(&destination[0], &sentinel);
        assert_eq!(last.stamp, 0);
        assert_eq!(copy(ptr::null(), 0, ptr::null_mut(), 0, &mut last), 0);
        assert_eq!(last.header.count, 0);

        let mut adjacent = [input, old];
        let p = adjacent.as_mut_ptr();
        assert_eq!(copy(p, 1, p.add(1), 1, &mut last), 1);
        equal(&adjacent[1], &input);
        // The out packet may cover the source after the copy has finished.
        let mut source = [input, old];
        let p = source.as_mut_ptr();
        assert_eq!(copy(p, 2, destination.as_mut_ptr(), 2, p), 2);
        equal(&destination[0], &input);
        equal(&destination[1], &old);
        equal(&source[0], &old);

        // readonly struct, scalar field and struct view share the same storage.
        assert_eq!(shared(&input, &input.stamp, &input, 1), input.stamp * 3);
        let stamp = -7000000000i64;
        narrow(&stamp, &mut target);
        assert_eq!(target.stamp, stamp);
        assert_eq!(target.header, old.header);
        assert_eq!(target.reading.to_bits(), old.reading.to_bits());

        let mut bytes = Bytes { first: 0, last: 0 };
        let mut small = Small { tag: 0, value: 0, tail: 0 };
        write(&mut bytes, &mut small);
        assert_eq!((bytes.first, bytes.last), (0x11, 0x22));
        assert_eq!((small.tag, small.value, small.tail), (0x33, 0x4455, 0x66));
        // Cross-size outputs may overlap; only initialized fields are observed.
        let p = &mut small as *mut Small;
        write(p as *mut Bytes, p);
        assert_eq!((small.tag, small.value, small.tail), (0x33, 0x4455, 0x66));
    }
    println!("ok");
}

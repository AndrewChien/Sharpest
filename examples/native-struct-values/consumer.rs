include!("math.rs");
#[link(name="values")]
extern "C" {
    fn sharp_tiny(value: Tiny) -> Tiny;
    fn sharp_packet(value: Packet) -> Packet;
    fn snapshot(value: Packet, target: *mut Packet) -> Packet;
    fn sharp_mix(first: i32, second: f32, tiny: Tiny, fourth: f64, value: Packet,
        values: *const i32, length: i32, target: *mut Packet, previous: *mut Tiny) -> Packet;
    fn run() -> i32;
}
fn main() {
    unsafe {
        assert_eq!(run(), 0);
        let tiny=Tiny { reading: f32::from_bits(0x7fc12345) };
        assert_eq!(sharp_tiny(tiny).reading.to_bits(), tiny.reading.to_bits());
        let mut packet=make_packet();
        let saved=snapshot(packet, &mut packet);
        assert_eq!((saved.stamp, packet.stamp), (-5000000000, 99));
        let echoed=sharp_packet(saved);
        assert_eq!((echoed.header.version, echoed.header.kind, echoed.unit), (0x81,60000,0xd800));
        assert_eq!(echoed.reading.to_bits(), 0x8000000000000000);
        let values=[7,11];
        let mut previous=Tiny { reading: 0.0 };
        let mixed=sharp_mix(17,2.5,tiny,-3.25,saved,values.as_ptr(),2,&mut packet,&mut previous);
        assert_eq!((mixed.stamp, packet.stamp), (-5000000000,18));
        assert_eq!(previous.reading.to_bits(),0x7fc12345);
    }
    println!("ok");
}

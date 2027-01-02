#[link(name="binary")]
extern "C" {
    fn read32le(source:*const u8,length:i32)->u32;
    fn read32be(source:*const u8,length:i32)->u32;
    fn try_decode(source:*const u8,length:i32,value:*mut f64)->i32;
    fn try_encode(destination:*mut u8,length:i32,value:f64)->i32;
    fn reverse(value:u64)->u64;
    fn run()->i32;
}
fn main() {
    unsafe {
        assert_eq!(run(),0);
        let bytes=[0xa5,0x89,0xab,0xcd,0xef,0x5a];
        assert_eq!(read32le(bytes.as_ptr().add(1),4),u32::from_le_bytes(bytes[1..5].try_into().unwrap()));
        assert_eq!(read32be(bytes.as_ptr().add(1),4),u32::from_be_bytes(bytes[1..5].try_into().unwrap()));
        let mut output=[0xa5u8;10];
        let value=f64::from_bits(0x7ff8123456789abc);
        assert_eq!(try_encode(output.as_mut_ptr().add(1),8,value),1);
        assert_eq!(&output[1..9],&value.to_be_bytes());
        assert_eq!((output[0],output[9]),(0xa5,0xa5));
        let mut decoded=1.0;
        assert_eq!(try_decode(output.as_ptr().add(1),8,&mut decoded),1);
        assert_eq!(decoded.to_bits(),value.to_bits());
        assert_eq!(try_decode(output.as_ptr(),7,&mut decoded),0);
        assert_eq!(decoded.to_bits(),0);
        let saved=output;
        assert_eq!(try_encode(output.as_mut_ptr().add(1),7,value),0);
        assert_eq!(output,saved);
        assert_eq!(reverse(0x0123456789abcdef),0x0123456789abcdefu64.swap_bytes());
    }
    println!("ok");
}

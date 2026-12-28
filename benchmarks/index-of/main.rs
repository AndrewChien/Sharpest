use std::{arch::x86_64::*,slice};

// Same valid input domain as the Sharpest exports; the caller owns the buffers.
// Only complete, unaligned-safe SSE2 chunks are loaded.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn chars(data:*const u16,length:i32,value:i32)->i32 {
    let value=value as u16;
    let n=length as usize;
    let mut i=0;
    unsafe {
        let needle=_mm_set1_epi16(value as i16);
        while n-i>=8 {
            let v=_mm_loadu_si128(data.add(i).cast());
            let bits=_mm_movemask_epi8(_mm_cmpeq_epi16(v,needle)) as u32;
            if bits!=0 {return (i+bits.trailing_zeros() as usize/2) as i32;}
            i+=8;
        }
        while i<n {if *data.add(i)==value{return i as i32;}i+=1;}
    }
    -1
}

#[unsafe(no_mangle)]
pub unsafe extern "C" fn bytes(data:*const u8,length:i32,value:i32)->i32 {
    let value=value as u8;
    let n=length as usize;
    let mut i=0;
    unsafe {
        let needle=_mm_set1_epi8(value as i8);
        while n-i>=16 {
            let v=_mm_loadu_si128(data.add(i).cast());
            let bits=_mm_movemask_epi8(_mm_cmpeq_epi8(v,needle)) as u32;
            if bits!=0 {return (i+bits.trailing_zeros() as usize) as i32;}
            i+=16;
        }
        while i<n {if *data.add(i)==value{return i as i32;}i+=1;}
    }
    -1
}

#[unsafe(no_mangle)]
pub unsafe extern "C" fn iter_chars(data:*const u16,length:i32,value:i32)->i32 {
    if length==0{return -1;}
    unsafe {slice::from_raw_parts(data,length as usize)}.iter()
        .position(|&v|v==value as u16).map_or(-1,|i|i as i32)
}

#[unsafe(no_mangle)]
pub unsafe extern "C" fn iter_bytes(data:*const u8,length:i32,value:i32)->i32 {
    if length==0{return -1;}
    unsafe {slice::from_raw_parts(data,length as usize)}.iter()
        .position(|&v|v==value as u8).map_or(-1,|i|i as i32)
}

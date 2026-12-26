use std::{arch::x86_64::*,slice};

// SSE2 is part of the x86-64 baseline. Only complete, unaligned-safe chunks are loaded.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn chars(data:*const u16,length:i32,a:i32,b:i32)->i32 {
    let (a,b)=(a as u16,b as u16);
    let n=length as usize;
    let mut i=0;
    unsafe {
        let av=_mm_set1_epi16(a as i16);
        let bv=_mm_set1_epi16(b as i16);
        while n-i>=8 {
            let v=_mm_loadu_si128(data.add(i).cast());
            let bits=_mm_movemask_epi8(_mm_or_si128(_mm_cmpeq_epi16(v,av),_mm_cmpeq_epi16(v,bv))) as u32;
            if bits!=0 {return (i+bits.trailing_zeros() as usize/2) as i32;}
            i+=8;
        }
        while i<n {let v=*data.add(i);if v==a||v==b{return i as i32;}i+=1;}
    }
    -1
}

#[unsafe(no_mangle)]
pub unsafe extern "C" fn bytes(data:*const u8,length:i32,a:i32,b:i32)->i32 {
    let (a,b)=(a as u8,b as u8);
    let n=length as usize;
    let mut i=0;
    unsafe {
        let av=_mm_set1_epi8(a as i8);
        let bv=_mm_set1_epi8(b as i8);
        while n-i>=16 {
            let v=_mm_loadu_si128(data.add(i).cast());
            let bits=_mm_movemask_epi8(_mm_or_si128(_mm_cmpeq_epi8(v,av),_mm_cmpeq_epi8(v,bv))) as u32;
            if bits!=0 {return (i+bits.trailing_zeros() as usize) as i32;}
            i+=16;
        }
        while i<n {let v=*data.add(i);if v==a||v==b{return i as i32;}i+=1;}
    }
    -1
}

#[unsafe(no_mangle)]
pub unsafe extern "C" fn scalar_chars(data:*const u16,length:i32,a:i32,b:i32)->i32 {
    if length==0{return -1;}
    unsafe {slice::from_raw_parts(data,length as usize)}.iter()
        .position(|&v|v==a as u16||v==b as u16).map_or(-1,|i|i as i32)
}

#[unsafe(no_mangle)]
pub unsafe extern "C" fn scalar_bytes(data:*const u8,length:i32,a:i32,b:i32)->i32 {
    if length==0{return -1;}
    unsafe {slice::from_raw_parts(data,length as usize)}.iter()
        .position(|&v|v==a as u8||v==b as u8).map_or(-1,|i|i as i32)
}

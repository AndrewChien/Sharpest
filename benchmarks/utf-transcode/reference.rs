use std::{slice,str};

unsafe fn input<'a,T>(data:*const T,length:i32)->&'a [T]{
    assert!(length>=0);
    if length==0 {&[]}else{unsafe{slice::from_raw_parts(data,length as usize)}}
}
#[inline(never)] fn compare<T:PartialEq>(actual:&[T],expected:&[T])->i32{
    if actual.len()!=expected.len(){return 1;}
    for (a,b) in actual.iter().zip(expected){if a!=b{return 2;}}0
}
#[unsafe(no_mangle)] pub unsafe extern "C" fn decode(data:*const u8,length:i32,expected:*const u16,expected_length:i32,expected_error:i32)->i32{
    let source=unsafe{input(data,length)};let expected=unsafe{input(expected,expected_length)};
    let text=match str::from_utf8(source){Ok(s)=>s,Err(e)=>return if expected_error==e.valid_up_to() as i32&&expected.is_empty(){0}else{1}};
    if expected_error!=-1{return 1;}
    let count=text.encode_utf16().count();let mut result=Vec::with_capacity(count);
    result.extend(text.encode_utf16());compare(&result,expected)
}
#[unsafe(no_mangle)] pub unsafe extern "C" fn encode(data:*const u16,length:i32,expected:*const u8,expected_length:i32,expected_error:i32)->i32{
    let source=unsafe{input(data,length)};let expected=unsafe{input(expected,expected_length)};
    let mut count=0usize;let mut offset=0usize;
    for value in char::decode_utf16(source.iter().copied()){
        let scalar=match value{Ok(s)=>s,Err(_)=>return if expected_error==offset as i32&&expected.is_empty(){0}else{1}};
        let width=scalar.len_utf8();
        if count>i32::MAX as usize-width{return if expected_error==offset as i32&&expected.is_empty(){0}else{1};}
        count+=width;offset+=scalar.len_utf16();
    }
    if expected_error!=-1{return 1;}
    let mut result=Vec::with_capacity(count);
    for value in char::decode_utf16(source.iter().copied()){
        let mut bytes=[0u8;4];result.extend_from_slice(value.unwrap().encode_utf8(&mut bytes).as_bytes());
    }
    compare(&result,expected)
}

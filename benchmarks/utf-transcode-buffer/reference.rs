use std::{slice,str};

unsafe fn input<'a,T>(data:*const T,length:i32)->&'a [T]{
    assert!(length>=0);
    if length==0 {&[]}else{unsafe{slice::from_raw_parts(data,length as usize)}}
}
fn decode_into(source:&[u8],output:&mut [u16])->Result<usize,i32>{
    let text=str::from_utf8(source).map_err(|e|e.valid_up_to() as i32)?;
    let count=text.encode_utf16().count();
    if count>output.len(){return Err(-1);}
    for (to,value) in output.iter_mut().zip(text.encode_utf16()){*to=value;}
    Ok(count)
}
fn encode_into(source:&[u16],output:&mut [u8])->Result<usize,i32>{
    let (mut count,mut offset)=(0usize,0usize);
    for value in char::decode_utf16(source.iter().copied()){
        let scalar=value.map_err(|_|offset as i32)?;
        let width=scalar.len_utf8();
        if count>i32::MAX as usize-width{return Err(offset as i32);}
        count+=width;offset+=scalar.len_utf16();
    }
    if count>output.len(){return Err(-1);}
    let mut at=0;
    for value in char::decode_utf16(source.iter().copied()){
        let mut bytes=[0u8;4];let encoded=value.unwrap().encode_utf8(&mut bytes).as_bytes();
        output[at..at+encoded.len()].copy_from_slice(encoded);at+=encoded.len();
    }
    Ok(count)
}
fn check<T:PartialEq+Copy>(result:Result<usize,i32>,output:&[T],expected:&[T],capacity:usize,error:i32,sentinel:T)->i32{
    let success=error<0&&capacity>=expected.len();
    let (valid,written,actual_error)=match result{Ok(n)=>(true,n,-1),Err(e)=>(false,0,e)};
    if valid!=success||actual_error!=error||written!=if success{expected.len()}else{0}{return 1;}
    for (i,&value) in output.iter().enumerate(){
        if value!=if success&&i>0&&i<=expected.len(){expected[i-1]}else{sentinel}{return 2;}
    }
    0
}
#[unsafe(no_mangle)] pub unsafe extern "C" fn decode(data:*const u8,length:i32,expected:*const u16,expected_length:i32,capacity:i32,error:i32)->i32{
    if !(0..=65536).contains(&capacity){return 90;}
    let source=unsafe{input(data,length)};let expected=unsafe{input(expected,expected_length)};let n=capacity as usize;
    // Rust has no stable dynamic stack allocation; this is a bounded probe, not stack-size parity evidence.
    let mut storage=[0xA55Au16;65538];let output=&mut storage[..n+2];
    let result=decode_into(source,&mut output[1..n+1]);check(result,output,expected,n,error,0xA55A)
}
#[unsafe(no_mangle)] pub unsafe extern "C" fn encode(data:*const u16,length:i32,expected:*const u8,expected_length:i32,capacity:i32,error:i32)->i32{
    if !(0..=65536).contains(&capacity){return 90;}
    let source=unsafe{input(data,length)};let expected=unsafe{input(expected,expected_length)};let n=capacity as usize;
    let mut storage=[0xA5u8;65538];let output=&mut storage[..n+2];
    let result=encode_into(source,&mut output[1..n+1]);check(result,output,expected,n,error,0xA5)
}
#[unsafe(no_mangle)] pub unsafe extern "C" fn owned_decode(data:*const u8,length:i32,expected:*const u16,expected_length:i32,_capacity:i32,error:i32)->i32{
    let source=unsafe{input(data,length)};let expected=unsafe{input(expected,expected_length)};
    let text=match str::from_utf8(source){Ok(s)=>s,Err(e)=>return if error==e.valid_up_to() as i32&&expected.is_empty(){0}else{1}};
    if error!=-1{return 1;}
    let mut output=Vec::with_capacity(text.encode_utf16().count());output.extend(text.encode_utf16());
    if output.len()!=expected.len(){return 1;}if output==expected{0}else{2}
}
#[unsafe(no_mangle)] pub unsafe extern "C" fn owned_encode(data:*const u16,length:i32,expected:*const u8,expected_length:i32,_capacity:i32,error:i32)->i32{
    let source=unsafe{input(data,length)};let expected=unsafe{input(expected,expected_length)};
    let (mut count,mut offset)=(0usize,0usize);
    for value in char::decode_utf16(source.iter().copied()){
        let scalar=match value{Ok(s)=>s,Err(_)=>return if error==offset as i32&&expected.is_empty(){0}else{1}};
        if count>i32::MAX as usize-scalar.len_utf8(){return if error==offset as i32&&expected.is_empty(){0}else{1};}
        count+=scalar.len_utf8();offset+=scalar.len_utf16();
    }
    if error!=-1{return 1;}
    let mut output=Vec::with_capacity(count);
    for value in char::decode_utf16(source.iter().copied()){
        let mut bytes=[0u8;4];output.extend_from_slice(value.unwrap().encode_utf8(&mut bytes).as_bytes());
    }
    if output.len()!=expected.len(){return 1;}if output==expected{0}else{2}
}

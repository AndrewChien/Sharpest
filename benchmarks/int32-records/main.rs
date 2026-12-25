use std::slice;

fn summarize_bytes(data: &[u8]) -> (i32,i32,i32,i32) {
    let mut offset=0;
    let mut total=0i32;
    let mut count=0;
    while offset<data.len() {
        let start=offset;
        let newline=data[start..].iter().position(|&b| b==b'\n').map(|i| start+i);
        let mut end=newline.unwrap_or(data.len());
        if newline.is_some() && end>start && data[end-1]==b'\r' {end-=1;}
        let line=&data[start..end];
        let parsed=(|| {
            let tab=line.iter().position(|&b| b==b'\t')?;
            if tab==0 || line[..tab].iter().any(|&b| b==0||b==b'\r') {return None;}
            std::str::from_utf8(&line[..tab]).ok()?;
            let value=std::str::from_utf8(&line[tab+1..]).ok()?.parse::<i32>().ok()?;
            total.checked_add(value)
        })();
        match parsed {
            Some(value)=>{total=value;count+=1;},
            None=>return (0,0,0,start as i32),
        }
        match newline {Some(at)=>offset=at+1,None=>break}
    }
    (1,total,count,-1)
}

/// Caller provides a live shared readable region for the full synchronous call.
/// A null pointer with zero length denotes empty; malformed descriptors abort
/// before constructing a Rust slice, including in O2 and for unused bodies.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn summarize(data: *const u8,length: i32,part: i32)->i32 {
    if length<0 || data.is_null()&&length!=0 {std::process::exit(70);}
    let bytes=if length==0 {&[]} else {unsafe {slice::from_raw_parts(data,length as usize)}};
    let result=summarize_bytes(bytes);
    match part {0=>result.0,1=>result.1,2=>result.2,_=>result.3}
}

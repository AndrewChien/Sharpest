fn make(count: usize, kind: i32) -> String {
    let mut bytes=vec![0;count*if kind==0 {1} else {4}];
    for i in 0..count {
        if kind==0 {bytes[i]=((i*73)&127) as u8;}
        else {
            let value=(i+13)&4095;
            bytes[i*4]=240;
            bytes[i*4+1]=144;
            bytes[i*4+2]=128+(value>>6) as u8;
            bytes[i*4+3]=128+(value&63) as u8;
        }
    }
    String::from_utf8(bytes).unwrap()
}

#[unsafe(no_mangle)]
pub extern "C" fn read_byte(specification: i32,index: i32)->i32 {
    let a=make((specification>>3) as usize,(specification>>2)&1);
    let text=match specification&3 {
        0=>["A",a.as_str(),"\0中"].concat(),
        1=>[a.as_str(),"B",a.as_str()].concat(),
        2=>[a.as_str(),"B","C",a.as_str()].concat(),
        _=>["",a.as_str(),""].concat()
    };
    if index<0 {return text.len() as i32;}
    text.as_bytes().get(index as usize).map_or(-1,|&b|i32::from(b))
}

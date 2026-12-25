struct CsvOptions { delimiter:u16, quote:u16, escape:u16, skip:bool, comment:Option<u16> }

fn field(value:&CsvOptions,index:i32)->i32 {
    match index {
        0=>value.delimiter as i32,1=>value.quote as i32,2=>value.escape as i32,
        3=>value.skip as i32,4=>value.comment.is_some() as i32,
        5=>value.comment.map_or(-1,|c|c as i32),_=>-1
    }
}

#[unsafe(no_mangle)]
pub extern "C" fn options_preset(kind:i32,index:i32)->i32 {
    let value=CsvOptions { delimiter:59,quote:34,escape:if kind==0 {92} else {34},skip:false,comment:None };
    field(&value,index)
}

#[unsafe(no_mangle)]
pub extern "C" fn options_omitted(delimiter:i32,index:i32)->i32 {
    let value=CsvOptions { delimiter:delimiter as u16,quote:34,escape:34,skip:false,comment:None };
    field(&value,index)
}

#[unsafe(no_mangle)]
pub extern "C" fn options_explicit(delimiter:i32,comment:i32,enabled:i32,index:i32)->i32 {
    let value=CsvOptions {delimiter:delimiter as u16,quote:34,escape:34,skip:enabled!=0,
        comment:if comment<0 {None} else {Some(comment as u16)}};
    field(&value,index)
}

#[unsafe(no_mangle)]
pub extern "C" fn options_layout(index:i32)->i32 {
    let value=CsvOptions {delimiter:0,quote:0,escape:0,skip:false,comment:None};
    let start=&value as *const _ as usize;
    match index {
        0=>size_of::<CsvOptions>() as i32,1=>align_of::<CsvOptions>() as i32,
        2=>(&value.delimiter as *const _ as usize-start) as i32,
        3=>(&value.quote as *const _ as usize-start) as i32,
        4=>(&value.escape as *const _ as usize-start) as i32,
        5=>(&value.skip as *const _ as usize-start) as i32,
        6=>(&value.comment as *const _ as usize-start) as i32,_=>-1
    }
}

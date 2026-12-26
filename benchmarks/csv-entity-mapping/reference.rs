fn integer(input: &[u16]) -> Option<i32> {
    let space = |c: u16| c == 32 || (9..=13).contains(&c);
    let mut end=input.len();
    while end>0 && input[end-1]==0 {end-=1;}
    while end>0 && space(input[end-1]) {end-=1;}
    let mut start=0;
    while start<end && space(input[start]) {start+=1;}
    if start==end {return None;}
    let negative=input[start]==45;
    if negative || input[start]==43 {start+=1;}
    if start==end {return None;}
    let limit=if negative {2147483648u32} else {2147483647u32};
    let mut value=0u32;
    for &c in &input[start..end] {
        let digit=c.wrapping_sub(48);
        if digit>9 {return None;}
        value=value.checked_mul(10)?.checked_add(digit as u32)?;
        if value>limit {return None;}
    }
    Some(if negative {(0u32.wrapping_sub(value)) as i32} else {value as i32})
}

#[derive(Default)]
#[repr(C)]
struct Parsed { number:i32, flag:bool }
#[derive(Clone,Copy)]
#[repr(C)]
struct Error { record:i32, line:i32, column:i32 }
#[derive(Clone,Copy)]
#[repr(C)]
struct Range { start:i32, length:i32, quoted:bool, escaped:bool }
#[repr(C)]
struct Options { delimiter:u16, quote:u16, escape:u16, skip:bool, comment:Option<u16> }
#[repr(C)]
struct Row<'a> { input:&'a [u16], ranges:&'a [Range], options:Options, record:i32, line:i32 }
impl Row<'_> {
    fn field<'a>(&'a self,column:i32,scratch:&'a mut [u16])->&'a [u16] {
        assert!(column>=0);
        let Some(range)=self.ranges.get(column as usize) else {return &[];};
        let raw=&self.input[range.start as usize..(range.start+range.length) as usize];
        if range.escaped {
            let content=&raw[1..raw.len()-1];let mut src=0;let mut dst=0;
            while src<content.len() {
                if content[src]==self.options.escape && src+1<content.len() &&
                    (content[src+1]==self.options.escape || content[src+1]==self.options.quote) {src+=1;}
                scratch[dst]=content[src];src+=1;dst+=1;
            }
            &scratch[..dst]
        } else if range.quoted && raw.len()>=2 {&raw[1..raw.len()-1]} else {raw}
    }
}
fn boolean(input:&[u16])->Option<bool> {
    if input.len()==4 && input.iter().zip(b"true").all(|(&c,&b)|c|32==b as u16) {Some(true)}
    else if input.len()==5 && input.iter().zip(b"false").all(|(&c,&b)|c|32==b as u16) {Some(false)}
    else {None}
}
trait Converter {type Value;fn convert(&self,input:&[u16])->Option<Self::Value>;}
struct Integer;
struct Boolean;
impl Converter for Integer {type Value=i32;fn convert(&self,input:&[u16])->Option<i32>{integer(input)}}
impl Converter for Boolean {type Value=bool;fn convert(&self,input:&[u16])->Option<bool>{boolean(input)}}
trait Setter<T>{fn set(&self,entity:&mut Parsed,value:T);}
struct NumberSetter;
struct FlagSetter;
impl Setter<i32> for NumberSetter {fn set(&self,entity:&mut Parsed,value:i32){entity.number=value;}}
impl Setter<bool> for FlagSetter {fn set(&self,entity:&mut Parsed,value:bool){entity.flag=value;}}
trait Mapping {fn apply(&self,row:&Row<'_>,scratch:&mut [u16])->Result<Parsed,i32>;}
struct Seed;
impl Mapping for Seed {fn apply(&self,_row:&Row<'_>,_scratch:&mut [u16])->Result<Parsed,i32>{Ok(Parsed::default())}}
#[repr(C)]
struct Field<P,C,S>{previous:P,converter:C,column:i32,setter:S}
impl<P:Mapping,C:Converter,S:Setter<C::Value>> Mapping for Field<P,C,S> {
    fn apply(&self,row:&Row<'_>,scratch:&mut [u16])->Result<Parsed,i32> {
        let mut entity=self.previous.apply(row,scratch)?;
        let value=self.converter.convert(row.field(self.column,scratch)).ok_or(self.column)?;
        self.setter.set(&mut entity,value);Ok(entity)
    }
}
fn apply(row:&Row<'_>,scratch:&mut [u16],order:i32)->Result<Parsed,Error> {
    let result=if order==0 {
        let first=Field{previous:Seed,converter:Integer,column:0,setter:NumberSetter};
        Field{previous:first,converter:Boolean,column:1,setter:FlagSetter}.apply(row,scratch)
    } else {
        let first=Field{previous:Seed,converter:Boolean,column:1,setter:FlagSetter};
        Field{previous:first,converter:Integer,column:0,setter:NumberSetter}.apply(row,scratch)
    };
    result.map_err(|column|Error{record:row.record,line:row.line,column})
}
fn direct(row:&Row<'_>,scratch:&mut [u16],order:i32)->Result<Parsed,Error> {
    let mut entity=Parsed::default();
    for step in 0..2 {
        let column=if order==0 {step} else {1-step};
        if column==0 {
            let value=integer(row.field(column,scratch)).ok_or(Error{record:row.record,line:row.line,column})?;
            entity.number=value;
        } else {
            let value=boolean(row.field(column,scratch)).ok_or(Error{record:row.record,line:row.line,column})?;
            entity.flag=value;
        }
    }
    Ok(entity)
}
fn run(input:&[u16],split:i32,flags:i32,order:i32,mapped:bool)->[i32;6] {
    assert!(split>=0 && split as usize<=input.len());
    let ranges=vec![Range{start:0,length:split,quoted:flags&1!=0,escaped:flags&2!=0},
        Range{start:split,length:input.len() as i32-split,quoted:flags&4!=0,escaped:flags&8!=0}];
    let row=Row{input,ranges:&ranges,options:Options{delimiter:59,quote:34,escape:92,skip:false,comment:None},record:17,line:23};
    let mut scratch=vec![0u16;input.len()];
    let result=if mapped {apply(&row,&mut scratch,order)} else {direct(&row,&mut scratch,order)};
    match result {Ok(p)=>[1,p.number,p.flag as i32,-1,-1,-1],Err(e)=>[0,0,0,e.record,e.line,e.column]}
}
unsafe fn foreign(data:*const u16,length:i32,split:i32,flags:i32,order:i32,
    number:*mut i32,flag:*mut i32,record:*mut i32,line:*mut i32,column:*mut i32,mapped:bool)->i32 {
    assert!(length>=0 && (length==0 || !data.is_null()) && (data.is_null() || data.addr()%2==0));
    for p in [number,flag,record,line,column] {assert!(!p.is_null() && p.addr()%4==0);}
    let values={let input=if length==0 {&[][..]} else {unsafe {std::slice::from_raw_parts(data,length as usize)}};
        run(input,split,flags,order,mapped)};
    unsafe {number.write(values[1]);flag.write(values[2]);record.write(values[3]);line.write(values[4]);column.write(values[5]);}values[0]
}
#[unsafe(no_mangle)]
pub unsafe extern "C" fn map(data:*const u16,length:i32,split:i32,flags:i32,order:i32,
    number:*mut i32,flag:*mut i32,record:*mut i32,line:*mut i32,column:*mut i32)->i32 {
    unsafe {foreign(data,length,split,flags,order,number,flag,record,line,column,true)}
}
#[unsafe(no_mangle)]
pub unsafe extern "C" fn direct_map(data:*const u16,length:i32,split:i32,flags:i32,order:i32,
    number:*mut i32,flag:*mut i32,record:*mut i32,line:*mut i32,column:*mut i32)->i32 {
    unsafe {foreign(data,length,split,flags,order,number,flag,record,line,column,false)}
}
fn buffer_run(count:i32,order:i32,mapped:bool)->i32 {
    assert!(count>=0);let mut input=vec![55u16;count as usize+4];
    input[count as usize..].copy_from_slice(&[84,114,117,101]);
    let out=run(&input,count,0,order,mapped);out[0].wrapping_mul(3).wrapping_add(out[1]).wrapping_add(out[2])
}
#[unsafe(no_mangle)]
pub extern "C" fn buffer(count:i32,order:i32)->i32 {buffer_run(count,order,true)}
#[unsafe(no_mangle)]
pub extern "C" fn direct_buffer(count:i32,order:i32)->i32 {buffer_run(count,order,false)}
#[cfg(layout_probe)]
fn main(){
    type Mapping=Field<Field<Seed,Integer,NumberSetter>,Boolean,FlagSetter>;
    fn layout<T>(name:&str){println!("{name} size={} align={}",size_of::<T>(),align_of::<T>());}
    layout::<Parsed>("Parsed");layout::<Error>("Error");layout::<Row>("Row");layout::<Options>("Options");
    layout::<Range>("Range");layout::<Mapping>("Mapping");layout::<Seed>("Seed");layout::<Result<Parsed,Error>>("Result");
    println!("Row offsets={}/{}/{}/{}/{}",std::mem::offset_of!(Row,input),std::mem::offset_of!(Row,ranges),std::mem::offset_of!(Row,options),std::mem::offset_of!(Row,record),std::mem::offset_of!(Row,line));
}

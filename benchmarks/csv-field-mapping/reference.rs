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
trait Converter {type Value;fn convert(&self,input:&[u16])->Option<Self::Value>;}
struct Integer;
struct NullableInteger;
impl Converter for Integer {
    type Value=i32;
    fn convert(&self,input:&[u16])->Option<i32> {integer(input)}
}
impl Converter for NullableInteger {
    type Value=Option<i32>;
    fn convert(&self,input:&[u16])->Option<Option<i32>> {
        if input.iter().all(|&c|char::from_u32(c as u32).is_some_and(char::is_whitespace)) {Some(None)}
        else {integer(input).map(Some)}
    }
}
trait Mapping:Converter {fn column_index(&self)->i32;}
#[repr(C)]
struct FieldMapping<C:Converter> {converter:C,column:i32}
impl<C:Converter> Converter for FieldMapping<C> {
    type Value=C::Value;
    fn convert(&self,input:&[u16])->Option<C::Value> {self.converter.convert(input)}
}
impl<C:Converter> Mapping for FieldMapping<C> {fn column_index(&self)->i32 {self.column}}
#[derive(Clone,Copy)]
#[repr(C)]
struct Range {start:i32,length:i32,quoted:bool,escaped:bool}
struct Row<'a> {input:&'a [u16],ranges:&'a [Range]}
impl Row<'_> {
    fn field<'a>(&'a self,column:i32,scratch:&'a mut [u16])->&'a [u16] {
        assert!(column>=0);
        let Some(range)=self.ranges.get(column as usize) else {return &[];};
        let raw=&self.input[range.start as usize..(range.start+range.length) as usize];
        if range.escaped {
            let content=&raw[1..raw.len()-1];let mut src=0;let mut dst=0;
            while src<content.len() {
                if content[src]==92 && src+1<content.len() && (content[src+1]==92 || content[src+1]==34) {src+=1;}
                scratch[dst]=content[src];src+=1;dst+=1;
            }
            &scratch[..dst]
        } else if range.quoted && raw.len()>=2 {&raw[1..raw.len()-1]} else {raw}
    }
}
fn apply<M:Mapping>(mapping:&M,row:&Row<'_>,scratch:&mut [u16])->Option<M::Value> {
    mapping.convert(row.field(mapping.column_index(),scratch))
}
fn run(input:&[u16],split:i32,column:i32,mode:i32,flags:i32,mapped:bool)->(i32,i32) {
    assert!(split>=0 && split as usize<=input.len());
    let ranges=vec![Range{start:0,length:split,quoted:false,escaped:false},Range{start:split,length:input.len() as i32-split,quoted:flags&1!=0,escaped:flags&2!=0}];
    let row=Row{input,ranges:&ranges};let mut scratch=vec![0u16;input.len()];
    if mode==0 {
        let value=if mapped {apply(&FieldMapping{converter:Integer,column},&row,&mut scratch)}
            else {integer(row.field(column,&mut scratch))};
        value.map_or((0,0),|v|(2,v))
    } else {
        let value=if mapped {apply(&FieldMapping{converter:NullableInteger,column},&row,&mut scratch)}
            else {NullableInteger.convert(row.field(column,&mut scratch))};
        value.map_or((0,0),|v|v.map_or((1,0),|n|(2,n)))
    }
}
unsafe fn foreign(data:*const u16,length:i32,split:i32,column:i32,mode:i32,flags:i32,output:*mut i32,mapped:bool)->i32 {
    assert!(length>=0 && (length==0 || !data.is_null()) && (data.is_null() || data.addr()%2==0));
    assert!(!output.is_null() && output.addr()%4==0);
    let (status,value)={
        let input=if length==0 {&[][..]} else {unsafe {std::slice::from_raw_parts(data,length as usize)}};
        run(input,split,column,mode,flags,mapped)
    };
    unsafe {output.write(value);}status
}
#[unsafe(no_mangle)]
pub unsafe extern "C" fn map(data:*const u16,length:i32,split:i32,column:i32,mode:i32,flags:i32,output:*mut i32)->i32 {
    unsafe {foreign(data,length,split,column,mode,flags,output,true)}
}
#[unsafe(no_mangle)]
pub unsafe extern "C" fn direct(data:*const u16,length:i32,split:i32,column:i32,mode:i32,flags:i32,output:*mut i32)->i32 {
    unsafe {foreign(data,length,split,column,mode,flags,output,false)}
}
#[unsafe(no_mangle)]
pub extern "C" fn buffer(length:i32,mode:i32)->i32 {
    assert!(length>=0);let input=vec![55u16;length as usize];
    let (status,value)=run(&input,0,1,mode,0,true);status.wrapping_mul(3).wrapping_add(value)
}
#[unsafe(no_mangle)]
pub extern "C" fn direct_buffer(length:i32,mode:i32)->i32 {
    assert!(length>=0);let input=vec![55u16;length as usize];
    let (status,value)=run(&input,0,1,mode,0,false);status.wrapping_mul(3).wrapping_add(value)
}
#[cfg(layout_probe)]
fn main() {
    fn layout<T>(name:&str){println!("{name} size={} align={}",size_of::<T>(),align_of::<T>());}
    layout::<FieldMapping<Integer>>("IntegerMapping");layout::<FieldMapping<NullableInteger>>("NullableIntegerMapping");
    layout::<Range>("CsvFieldRange");layout::<Integer>("Int32FieldConverter");
    println!("Mapping offsets={}/{}",std::mem::offset_of!(FieldMapping<Integer>,converter),std::mem::offset_of!(FieldMapping<Integer>,column));
}

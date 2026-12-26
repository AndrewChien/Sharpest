// Reader/field semantics derived from the pinned TinyCsvParser MIT migration.
use std::slice;

#[derive(Clone, Copy, Default)]
struct Field { start:i32, length:i32, quoted:bool, unescape:bool }
#[derive(Clone, Copy)]
struct Options { delimiter:u16, quote:u16, escape:u16, skip:bool, comment:Option<u16> }
struct Reader {
    input:Box<[u16]>, ranges:Box<[Field]>, options:Options,
    position:usize, line:i32, next_index:i32, initialized:bool,
}
struct Record { start:usize, length:usize, lines:i32, index:i32, line:i32, kind:i32, count:usize, error:Option<(i32,String)> }

fn whitespace(c:u16)->bool {
    matches!(c,9..=13|32|0x85|0xa0|0x1680|0x2000..=0x200a|0x2028|0x2029|0x202f|0x205f|0x3000)
}

impl Reader {
    fn comment(&self,start:usize,length:usize)->bool {
        let Some(comment)=self.options.comment else { return false; };
        let mut i=start;
        while i<start+length && whitespace(self.input[i]) { i+=1; }
        i<start+length && self.input[i]==comment
    }
    fn split(&mut self,record:&mut Record)->bool {
        let mut count=0;
        let mut field_start=0;
        let mut state=0;
        let mut unescape=false;
        let mut i=0;
        while i<record.length {
            if count>=self.ranges.len() { record.count=count;return true; }
            let c=self.input[record.start+i];
            match state {
                0=>{
                    if c==self.options.quote {
                        if i!=field_start {
                            record.error=Some((count as i32,format!("Unexpected quote character at position {}. Quotes must enclose the whole field.",i+1)));
                            record.count=count;return false;
                        }
                        state=1;
                    } else if c==self.options.delimiter {
                        self.ranges[count]=Field {start:field_start as i32,length:(i-field_start) as i32,quoted:false,unescape:false};
                        count+=1;field_start=i+1;
                    }
                },
                1=>{
                    if c==self.options.escape && i+1<record.length && self.input[record.start+i+1]==self.options.quote ||
                        c==self.options.escape && i+1<record.length && self.input[record.start+i+1]==self.options.escape {
                        i+=1;unescape|=self.input[record.start+i]==self.options.quote;
                    } else if c==self.options.quote { state=2; }
                },
                _=>{
                    if c==self.options.delimiter {
                        self.ranges[count]=Field {start:field_start as i32,length:(i-field_start) as i32,quoted:true,unescape};
                        count+=1;field_start=i+1;state=0;unescape=false;
                    } else {
                        let character=char::from_u32(c as u32).expect("The UTF-8 error cannot encode an isolated surrogate");
                        record.error=Some((count as i32,format!("Unexpected character '{}' after closing quote at position {}.",character,i+1)));
                        record.count=count;return false;
                    }
                }
            }
            i+=1;
        }
        if count<self.ranges.len() {
            self.ranges[count]=Field {start:field_start as i32,length:(record.length-field_start) as i32,quoted:state!=0,unescape};
            count+=1;record.count=count;false
        } else { record.count=count;true }
    }
    fn next(&mut self)->Option<Record> {
        while self.position<self.input.len() {
            let start=self.position;
            let mut lines=0;
            let mut in_quotes=false;
            let mut length=0;
            while self.position<self.input.len() {
                let line_start=self.position;
                let mut end=line_start;
                while end<self.input.len() && self.input[end]!=10 && self.input[end]!=13 { end+=1; }
                let mut next=end;
                if next<self.input.len() {
                    let terminator=self.input[next];next+=1;
                    if terminator==13 && next<self.input.len() && self.input[next]==10 { next+=1; }
                }
                lines+=1;self.position=next;
                if lines==1 && self.comment(line_start,end-line_start) { length=end-start;break; }
                let mut field_start=lines==1;
                let mut i=line_start;
                while i<end {
                    if in_quotes && self.input[i]==self.options.escape && i+1<end &&
                        (self.input[i+1]==self.options.quote || self.input[i+1]==self.options.escape) { i+=1; }
                    else if self.input[i]==self.options.quote && (in_quotes || field_start) { in_quotes=!in_quotes; }
                    field_start=!in_quotes && self.input[i]==self.options.delimiter;i+=1;
                }
                length=if in_quotes {self.position-start} else {end-start};
                if !in_quotes { break; }
            }
            let mut record=Record {start,length,lines,index:-1,line:self.line,kind:0,count:0,error:None};
            self.line+=lines;
            if in_quotes {
                record.kind=2;record.index=self.next_index;self.next_index+=1;
                record.error=Some((0,"Unclosed quote at end of file".to_owned()));return Some(record);
            }
            if self.comment(start,length) {record.kind=1;return Some(record);}
            if !self.initialized {self.initialized=true;if self.options.skip {continue;}}
            record.index=self.next_index;self.next_index+=1;
            while self.split(&mut record) {
                let capacity=if self.ranges.is_empty() {1} else {self.ranges.len().checked_mul(2).unwrap()};
                self.ranges=vec![Field::default();capacity].into_boxed_slice();
            }
            if record.error.is_some() {record.kind=2;}
            return Some(record);
        }
        None
    }
}

struct Row<'a> { line:&'a [u16], ranges:&'a [Field], options:Options }
impl Row<'_> {
    fn raw(&self,index:i32)->Option<(&[u16],&Field)> {
        if index>=self.ranges.len() as i32 {return None;}
        let r=&self.ranges[index as usize];
        Some((&self.line[r.start as usize..(r.start as usize).checked_add(r.length as usize).unwrap()],r))
    }
    fn content<'a>(&self,raw:&'a [u16])->&'a [u16] {&raw[1..raw.len().checked_sub(1).unwrap()]}
    fn decode(&self,content:&[u16],mut write:impl FnMut(usize,u16))->usize {
        let(mut src,mut dst)=(0,0);
        while src<content.len() {
            let mut c=content[src];
            if c==self.options.escape && src+1<content.len() && (content[src+1]==self.options.quote||content[src+1]==self.options.escape) {
                src+=1;c=content[src];
            }
            write(dst,c);src+=1;dst+=1;
        }
        dst
    }
    fn view<'a>(&'a self,index:i32,scratch:&'a mut [u16])->&'a [u16] {
        let Some((raw,r))=self.raw(index) else {return &[];};
        if r.unescape {
            let content=self.content(raw);let length=self.decode(content,|_,_|{});
            let destination=&mut scratch[..length];
            self.decode(content,|i,c|destination[i]=c);return destination;
        }
        if r.quoted&&raw.len()>=2 {self.content(raw)} else {raw}
    }
    fn owned(&self,index:i32)->Box<[u16]> {
        let Some((raw,r))=self.raw(index) else {return Box::default();};
        if !r.quoted {return raw.into();}
        if !r.unescape {return if raw.len()<2 {Box::default()} else {self.content(raw).into()};}
        let content=self.content(raw);let length=self.decode(content,|_,_|{});
        let mut data=vec![0u16;length].into_boxed_slice();
        self.decode(content,|i,c|data[i]=c);data
    }
}


fn mix(hash:i32,value:i32)->i32 {hash.wrapping_mul(16777619)^value}
fn field_hash(mut hash:i32,field:&[u16])->i32 {
    hash=mix(hash,field.len() as i32);for &c in field {hash=mix(hash,c as i32);}hash
}
fn record_hash(mut hash:i32,record:&Record)->i32 {
    for value in [record.kind,record.index,record.line,record.lines,record.count as i32] {hash=mix(hash,value);}hash
}
impl Reader {
    fn row(&self,record:&Record)->Row<'_> {
        Row{line:&self.input[record.start..record.start+record.length],ranges:&self.ranges[..record.count],options:self.options}
    }
    fn reset(&mut self) {
        self.input=Box::default();self.position=0;self.line=1;self.next_index=0;self.initialized=false;
    }
}
#[unsafe(no_mangle)]
pub unsafe extern "C" fn csv_scan(data:*const u16,length:i32,mode:i32,delimiter:i32,quote:i32,escape:i32,
    skip:i32,comment:i32,range_capacity:i32,scratch_capacity:i32,saved_capacity:i32)->i32 {
    if length<0 || (length>0 && data.is_null()) || range_capacity<0 || scratch_capacity<0 || saved_capacity<0 {std::process::exit(70);}
    let source=if length==0 {&[][..]} else {unsafe {slice::from_raw_parts(data,length as usize)}};
    let mut reader=Reader {input:source.into(),ranges:vec![Field::default();range_capacity as usize].into_boxed_slice(),
        options:Options {delimiter:delimiter as u16,quote:quote as u16,escape:escape as u16,skip:skip!=0,comment:if comment<0 {None} else {Some(comment as u16)}},
        position:0,line:1,next_index:0,initialized:false};
    let mut records=-2128831035;let mut values=-2128831035;
    if mode==0 {
        let mut scratch=vec![0u16;scratch_capacity as usize].into_boxed_slice();
        while let Some(record)=reader.next() {
            records=record_hash(records,&record);
            let row=reader.row(&record);
            for i in 0..row.ranges.len() {values=field_hash(values,row.view(i as i32,&mut scratch));}
        }
        reader.reset();
    } else {
        let mut saved=Vec::with_capacity(saved_capacity as usize);
        while let Some(record)=reader.next() {
            records=record_hash(records,&record);
            let row=reader.row(&record);
            for i in 0..row.ranges.len() {saved.push(row.owned(i as i32));}
        }
        reader.reset();for field in &saved {values=field_hash(values,field);}
    }
    mix(records,values)
}

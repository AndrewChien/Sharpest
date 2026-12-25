use std::slice;

#[derive(Clone, Copy, Default)]
struct Field { start:i32, length:i32, quoted:bool, unescape:bool }
struct Options { escape:u16, skip:bool, comment:Option<u16> }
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
                    if c==34 {
                        if i!=field_start {
                            record.error=Some((count as i32,format!("Unexpected quote character at position {}. Quotes must enclose the whole field.",i+1)));
                            record.count=count;return false;
                        }
                        state=1;
                    } else if c==59 {
                        self.ranges[count]=Field {start:field_start as i32,length:(i-field_start) as i32,quoted:false,unescape:false};
                        count+=1;field_start=i+1;
                    }
                },
                1=>{
                    if c==self.options.escape && i+1<record.length && matches!(self.input[record.start+i+1],34) ||
                        c==self.options.escape && i+1<record.length && self.input[record.start+i+1]==self.options.escape {
                        i+=1;unescape|=self.input[record.start+i]==34;
                    } else if c==34 { state=2; }
                },
                _=>{
                    if c==59 {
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
                        (self.input[i+1]==34 || self.input[i+1]==self.options.escape) { i+=1; }
                    else if self.input[i]==34 && (in_quotes || field_start) { in_quotes=!in_quotes; }
                    field_start=!in_quotes && self.input[i]==59;i+=1;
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

#[unsafe(no_mangle)]
pub unsafe extern "C" fn reader_probe(data:*const u16,length:i32,skip:i32,escape:i32,comment:i32,capacity:i32,selector:i32)->i32 {
    if length<0 || (length>0 && data.is_null()) || capacity<0 { std::process::exit(70); }
    let source=if length==0 { &[][..] } else { unsafe {slice::from_raw_parts(data,length as usize)} };
    let mut reader=Reader {input:source.into(),ranges:vec![Field::default();capacity as usize].into_boxed_slice(),
        options:Options {escape:escape as u16,skip:skip!=0,comment:if comment<0 {None} else {Some(comment as u16)}},
        position:0,line:1,next_index:0,initialized:false};
    let mut cursor=0;
    let mut result=-999;
    let mut observe=|value:i32| {if cursor==selector {result=value;}cursor+=1;};
    while let Some(record)=reader.next() {
        observe(record.kind);observe(record.index);observe(record.line);observe(record.lines);observe(record.length as i32);
        for c in &reader.input[record.start..record.start+record.length] {observe(*c as i32);}
        observe(record.count as i32);
        for field in &reader.ranges[..record.count] {observe(field.start);observe(field.length);observe(field.quoted as i32);observe(field.unescape as i32);}
        observe(record.error.is_some() as i32);
        if let Some((column,message))=record.error {
            observe(record.index);observe(record.line);observe(column);observe(message.len() as i32);
            for b in message.bytes() {observe(b as i32);}
        }
    }
    observe(0);observe(0);observe(0);observe(-1);observe(reader.ranges.len() as i32);
    if selector==-1 {cursor} else {result}
}

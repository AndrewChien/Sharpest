use std::slice;

#[repr(C)]
pub struct FieldRange { start:i32, length:i32, quoted:bool, unescape:bool }
struct Row<'a> { line:&'a [u16], ranges:&'a [FieldRange], quote:u16, escape:u16 }
impl Row<'_> {
    fn raw(&self,index:i32)->Option<(&[u16],&FieldRange)> {
        if index>=self.ranges.len() as i32 {return None;}
        let r=&self.ranges[index as usize];
        Some((&self.line[r.start as usize..(r.start as usize).checked_add(r.length as usize).unwrap()],r))
    }
    fn content<'a>(&self,raw:&'a [u16])->&'a [u16] {&raw[1..raw.len().checked_sub(1).unwrap()]}
    fn decode(&self,content:&[u16],mut write:impl FnMut(usize,u16))->usize {
        let(mut src,mut dst)=(0,0);
        while src<content.len() {
            let mut c=content[src];
            if c==self.escape && src+1<content.len() && (content[src+1]==self.quote||content[src+1]==self.escape) {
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
unsafe fn input<'a,T>(p:*const T,n:i32)->&'a [T] {
    assert!(n>=0);if n==0 {&[]} else {unsafe {slice::from_raw_parts(p,n as usize)}}
}
#[unsafe(no_mangle)]
pub unsafe extern "C" fn probe(line:*const u16,n:i32,flags:i32,index:i32,quote:i32,escape:i32,path:i32,selector:i32)->i32 {
    let line=unsafe{input(line,n)};
    let ranges=vec![FieldRange{start:1,length:n-2,quoted:flags&1!=0,unescape:flags&2!=0}].into_boxed_slice();
    let row=Row{line,ranges:&ranges,quote:quote as u16,escape:escape as u16};
    if path==0 {
        let mut scratch=vec![0xabcdu16;line.len()+3].into_boxed_slice();let value=row.view(index,&mut scratch);
        let length=value.len();let result=if selector<0 {length as i32} else {value[selector as usize] as i32};
        let start=if index==0&&flags&2!=0 {length} else {0};
        if scratch[start..].iter().any(|c|*c!=0xabcd) {return -999;}
        result
    } else {
        let value=row.owned(index);if selector<0 {value.len() as i32} else {value[selector as usize] as i32}
    }
}
#[unsafe(no_mangle)]
pub extern "C" fn retained(length:i32,mode:i32,seed:i32)->i32 {
    if length<0 {return -1;}
    let n=length as usize;let mut line=vec![0u16;n+4].into_boxed_slice();
    line[0]=34;line[n+3]=34;line[n+1]=34;line[n+2]=34;
    for i in 0..n {line[i+1]=seed.wrapping_add((i as i32).wrapping_mul(17)) as u16;}
    let mut ranges=vec![FieldRange{start:0,length:length+4,quoted:true,unescape:true}].into_boxed_slice();
    let row=Row{line:&line,ranges:&ranges,quote:34,escape:34};
    if mode&1==0 {
        let size=row.decode(row.content(&line),|_,_|{});
        let mut scratch=vec![0u16;size].into_boxed_slice();let value=row.view(0,&mut scratch);
        value.iter().fold(value.len() as i32,|a,c|a.wrapping_add(*c as i32))
    } else {
        let text=row.owned(0);line[1]=122;ranges[0]=FieldRange{start:0,length:0,quoted:false,unescape:false};
        text.iter().fold(text.len() as i32,|a,c|a.wrapping_add(*c as i32))
    }
}

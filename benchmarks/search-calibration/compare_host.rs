use std::{env,fs,io::{BufWriter,Write},mem,ptr};

type Search=unsafe extern "C" fn(*const u8,i32,i32,i32)->i32;
#[link(name="kernel32")]
unsafe extern "system" {
    fn LoadLibraryW(path:*const u16)->isize;
    fn FreeLibrary(module:isize)->i32;
    fn GetProcAddress(module:isize,name:*const u8)->*mut ();
    fn GetModuleFileNameW(module:isize,path:*mut u16,count:u32)->u32;
    fn GetModuleHandleW(name:*const u16)->isize;
    fn QueryPerformanceCounter(value:*mut i64)->i32;
    fn QueryPerformanceFrequency(value:*mut i64)->i32;
    fn GetCurrentProcessId()->u32;
    fn GetCurrentThreadId()->u32;
    fn GetCurrentProcessorNumber()->u32;
    fn GetCurrentProcess()->isize;
    fn GetCurrentThread()->isize;
    fn SetThreadAffinityMask(thread:isize,mask:usize)->usize;
    fn GetProcessTimes(process:isize,creation:*mut u64,exit:*mut u64,kernel:*mut u64,user:*mut u64)->i32;
    fn GetThreadTimes(thread:isize,creation:*mut u64,exit:*mut u64,kernel:*mut u64,user:*mut u64)->i32;
}
const LENGTHS:[usize;15]=[0,1,7,8,9,15,16,17,31,32,33,64,257,4096,262144];
const SEED:u32=0x5EED8C30;
const ORDERS:[[usize;4];4]=[[0,1,3,2],[1,2,0,3],[2,3,1,0],[3,0,2,1]];
fn clock()->i64 {let mut value=0;assert_ne!(unsafe{QueryPerformanceCounter(&mut value)},0);value}
fn cpu(thread:bool)->(u64,u64) {
    let (mut creation,mut exit,mut kernel,mut user)=(0,0,0,0);
    assert_ne!(unsafe{if thread{GetThreadTimes(GetCurrentThread(),&mut creation,&mut exit,&mut kernel,&mut user)}
        else{GetProcessTimes(GetCurrentProcess(),&mut creation,&mut exit,&mut kernel,&mut user)}},0);
    (kernel+user,creation)
}
fn js(text:&str)->String {
    let mut out=String::from("\"");
    for c in text.chars(){match c{'"'=>out.push_str("\\\""),'\\'=>out.push_str("\\\\"),
        c if c<' '=>out.push_str(&format!("\\u{:04x}",c as u32)),c=>out.push(c)}}out.push('"');out
}
fn module_path(module:isize)->String {
    let mut path=vec![0u16;32768];let size=unsafe{GetModuleFileNameW(module,path.as_mut_ptr(),path.len() as u32)};
    assert!(size>0&&(size as usize)<path.len());String::from_utf16(&path[..size as usize]).unwrap()
}
fn clr()->[isize;3] {
    ["coreclr.dll","clr.dll","mscoree.dll"].map(|s|{let name:Vec<_>=s.encode_utf16().chain(Some(0)).collect();unsafe{GetModuleHandleW(name.as_ptr())}})
}
fn shuffled(count:usize,state:&mut u32)->Vec<usize> {
    let mut values:Vec<_>=(0..count).collect();
    for i in (1..count).rev(){*state=state.wrapping_mul(1664525).wrapping_add(1013904223);values.swap(i,((*state as u64*(i+1) as u64)>>32) as usize);}values
}
fn role_order(index:u32,case:usize,pair:usize)->[usize;4] {
    let mut state=(SEED+index*180+case as u32)^0x9E3779B9;
    let labels=shuffled(4,&mut state);let pairs=shuffled(4,&mut state);
    ORDERS[pairs[pair]].map(|v|labels[v])
}
struct Case {width:usize,length:usize,first:i32,second:i32,expected:i32,calls:usize,storage:Vec<u16>,original:Vec<u16>}
impl Case {
    fn new(width:usize,length:usize,shape:usize)->Self {
        assert!([1,2].contains(&width)&&shape<6);
        let first=if width==2 {0xd800}else{0};
        let second=if shape==5 {first}else if width==2 {0xffff}else{255};
        let mut storage=vec![0x8181u16;(length*width+64).div_ceil(2)];
        let expected=if length==0||shape==0 {-1}else if shape==1||shape==4 {0}else if shape==2 {(length/2) as i32}else{length as i32-1};
        let data=unsafe{storage.as_mut_ptr().cast::<u8>().add(16+width)};
        let write=|at:usize,value:i32|unsafe{if width==2{data.add(at*2).cast::<u16>().write_unaligned(value as u16)}else{data.add(at).write(value as u8)}};
        if expected>=0 {write(expected as usize,if shape==4{first}else{second});if shape==4{write(length-1,second);}}
        let scanned=if expected<0 {length}else{expected as usize+1};
        let calls=(67108864/scanned.max(1)).clamp(256,2097152);
        let original=storage.clone();Self{width,length,first,second,expected,calls,storage,original}
    }
    fn source(&self)->*const u8 {if self.length==0 {ptr::null()}else{unsafe{self.storage.as_ptr().cast::<u8>().add(16+self.width)}}}
}
#[inline(never)]
unsafe fn batch(search:Search,c:&Case,results:&mut [i32]) {
    let data=c.source();
    for result in results {*result=unsafe{search(data,c.length as i32,c.first,c.second)};}
}
fn runs(results:&[i32])->Vec<(i32,u32)> {
    let mut out:Vec<(i32,u32)>=Vec::new();
    for &value in results {if let Some(last)=out.last_mut(){if last.0==value{last.1+=1;continue;}}out.push((value,1));}out
}
fn main() {
    assert!(cfg!(target_os="windows")&&cfg!(target_arch="x86_64")&&cfg!(target_endian="little"));assert_eq!(clr(),[0;3]);
    let args:Vec<_>=env::args().collect();assert_eq!(args.len(),8);
    let index:u32=args[5].parse().unwrap();assert!(index<7);let checking=args[6]=="check";assert!(checking||args[6]=="time");
    let previous=unsafe{SetThreadAffinityMask(GetCurrentThread(),4)};assert_ne!(previous,0);
    let order=ORDERS[index as usize%4];let mut modules=[0isize;4];
    for side in order{let path:Vec<_>=args[side+1].encode_utf16().chain(Some(0)).collect();modules[side]=unsafe{LoadLibraryW(path.as_ptr())};assert_ne!(modules[side],0);}
    assert_eq!(modules.iter().copied().collect::<std::collections::HashSet<_>>().len(),4);
    let addresses=modules.map(|m|[c"chars",c"bytes"].map(|name|unsafe{GetProcAddress(m,name.as_ptr().cast())}));
    assert!(addresses.iter().flatten().all(|p|!p.is_null()));
    let functions:[[Search;2];4]=addresses.map(|a|a.map(|p|unsafe{mem::transmute(p)}));
    let host=unsafe{GetModuleHandleW(ptr::null())};let mut frequency=0;assert_ne!(unsafe{QueryPerformanceFrequency(&mut frequency)},0);
    let entries=modules.iter().enumerate().map(|(side,&m)|format!("{{\"role\":{},\"base\":{},\"exports\":{:?},\"path\":{}}}",
        js(["a","b","after","rust"][side]),m,addresses[side].map(|p|p as usize),js(&module_path(m)))).collect::<Vec<_>>().join(",");
    let mut output=BufWriter::new(fs::OpenOptions::new().create_new(true).write(true).open(&args[7]).unwrap());
    let warmups=if checking{0}else{2};
    writeln!(output,concat!("{{\"protocol\":\"search-aa-paired-v1\",\"mode\":{},\"index\":{},\"load_order\":{:?},\"pid\":{},\"tid\":{},",
        "\"creation_filetime\":{},\"frequency\":{},\"start_qpc\":{},\"host\":{},\"host_base\":{},\"batch_entry\":{},",
        "\"clr\":{:?},\"warmups\":{},\"samples\":8,\"affinity\":4,\"previous_affinity\":{},\"modules\":[{}]}}"),
        js(&args[6]),index,order,unsafe{GetCurrentProcessId()},unsafe{GetCurrentThreadId()},cpu(false).1,frequency,clock(),
        js(&module_path(host)),host,batch as *const () as usize,clr(),warmups,previous,entries).unwrap();
    let cases:Vec<_>=[2,1].into_iter().flat_map(|w|LENGTHS.into_iter().flat_map(move|n|(0..6).map(move|s|Case::new(w,n,s)))).collect();
    assert_eq!(cases.len(),180);let mut state=SEED+index;let mut rows=0;
    for pair in 0..4 {for ci in shuffled(cases.len(),&mut state){
        let c=&cases[ci];let count=if checking{128}else{c.calls};let mut results=vec![i32::MIN;count];
        if pair==0 {for side in 0..4{for _ in 0..warmups{unsafe{batch(functions[side][if c.width==2{0}else{1}],c,&mut results)};
            assert!(results.iter().all(|&r|r==c.expected));assert_eq!(c.storage,c.original);}}}
        let sides=role_order(index,ci,pair);
        for sample in [pair*2,pair*2+1] {let mut order=sides;if sample%2==1 {order.reverse();}
            for side in order {
                results.fill(i32::MIN);let pc=cpu(false).0;let tc=cpu(true).0;let first_cpu=unsafe{GetCurrentProcessorNumber()};let start=clock();
                unsafe{batch(functions[side][if c.width==2{0}else{1}],c,&mut results)};
                let end=clock();let last_cpu=unsafe{GetCurrentProcessorNumber()};let thread_cpu=cpu(true).0-tc;let process_cpu=cpu(false).0-pc;
                let runs=runs(&results);let intact=c.storage==c.original;
                let values=runs.iter().map(|(value,n)|format!("[{value},{n}]")).collect::<Vec<_>>().join(",");
                writeln!(output,"{{\"case\":{ci},\"sample\":{sample},\"side\":{side},\"calls\":{count},\"start\":{start},\"end\":{end},\"thread_cpu\":{thread_cpu},\"process_cpu\":{process_cpu},\"first_cpu\":{first_cpu},\"last_cpu\":{last_cpu},\"source_intact\":{intact},\"returns\":[{values}]}}").unwrap();
                if !intact||runs.iter().any(|&(r,_)|r!=c.expected) {output.flush().unwrap();eprintln!("Full return/source check failed: case={ci},sample={sample},side={side}");std::process::exit(101);}
                rows+=1;
            }
        }
    }}
    assert_eq!(clr(),[0;3]);writeln!(output,"{{\"end_qpc\":{},\"rows\":{rows},\"clr\":{:?}}}",clock(),clr()).unwrap();output.flush().unwrap();
    for module in modules {assert_ne!(unsafe{FreeLibrary(module)},0);}assert_ne!(unsafe{SetThreadAffinityMask(GetCurrentThread(),previous)},0);
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test] fn full_first_match_oracle_and_source_guards() {
        for width in [2,1]{for length in LENGTHS{for shape in 0..6{
            let c=Case::new(width,length,shape);let actual=(0..length).find(|&i|{
                let value=unsafe{if width==2{c.source().add(i*2).cast::<u16>().read_unaligned() as i32}else{c.source().add(i).read() as i32}};
                value==c.first||value==c.second
            }).map_or(-1,|i|i as i32);
            assert_eq!(actual,c.expected);assert_eq!(c.storage,c.original);assert!((256..=2097152).contains(&c.calls));
        }}}
    }
    #[test] fn run_encoding_keeps_every_return_including_bad_and_sentinel_values() {
        assert_eq!(runs(&[7,7,-1,7,i32::MIN,i32::MIN]),vec![(7,2),(-1,1),(7,1),(i32::MIN,2)]);
    }
    #[test] fn all_mirrored_orders_have_equal_positions_and_adjacencies() {
        for index in 0..7 {for case in 0..180 {
            let mut positions=[[0;4];4];let mut adjacency=[[0;4];4];let mut orders=std::collections::HashMap::new();
            for pair in 0..4 {let order=role_order(index,case,pair);let mut mirror=order;mirror.reverse();
                for o in [order,mirror]{*orders.entry(o).or_insert(0)+=1;for (i,side) in o.into_iter().enumerate(){positions[side][i]+=1;}for p in o.windows(2){adjacency[p[0]][p[1]]+=1;}}}
            assert_eq!(positions,[[2;4];4]);assert_eq!(adjacency,[[0,2,2,2],[2,0,2,2],[2,2,0,2],[2,2,2,0]]);assert_eq!(orders.len(),4);assert!(orders.values().all(|&n|n==2));
        }}
    }
}

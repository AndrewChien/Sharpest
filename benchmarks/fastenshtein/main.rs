use std::slice;

// UTF-16 code units, including unpaired surrogates: Rust char is not equivalent.
fn distance_units(a: &[u16], b: &[u16]) -> i32 {
    if b.is_empty() { return a.len() as i32; }
    let mut costs: Vec<i32> = (1..=b.len() as i32).collect();
    for (i,&first) in a.iter().enumerate() {
        let mut diagonal=i as i32;
        let mut left=i as i32;
        for (j,&second) in b.iter().enumerate() {
            let above=costs[j];
            let current=if first==second {diagonal} else {1+diagonal.min(left).min(above)};
            costs[j]=current;
            diagonal=above;
            left=current;
        }
    }
    costs[b.len()-1]
}

/// Caller guarantees readable aligned u16 storage remains live and unmodified
/// for the synchronous call. Both descriptors are checked before either read.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn distance(a:*const u16,n:i32,b:*const u16,m:i32)->i32 {
    if [(a,n),(b,m)].iter().any(|&(p,len)|len<0 || p.is_null()&&len!=0 || p as usize%2!=0) {
        std::process::exit(70);
    }
    let first=if n==0 {&[]} else {unsafe {slice::from_raw_parts(a,n as usize)}};
    let second=if m==0 {&[]} else {unsafe {slice::from_raw_parts(b,m as usize)}};
    distance_units(first,second)
}

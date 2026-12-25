fn arrays(count: usize, seed: i32) -> (Vec<i32>, Vec<i32>) {
    let mut a=vec![0;count]; let mut b=vec![0;count];
    for i in 0..count {
        a[i]=seed.wrapping_add(17i32.wrapping_mul(i as i32))&65535;
        b[i]=seed.wrapping_sub(3i32.wrapping_mul(i as i32))&65535;
    }
    (a,b)
}

#[unsafe(no_mangle)]
pub extern "C" fn read(count: i32, seed: i32) -> i32 {
    if count<0 { return -1; }
    let n=count as usize;
    let (a,b)=arrays(n,seed);
    let selected=if seed&1==0 { &a[..] } else { &b[..] };
    let mut sum=0;
    for &value in &selected[n/4..] { sum=(sum+value)&65535; }
    sum
}

#[unsafe(no_mangle)]
pub extern "C" fn mutate(count: i32, seed: i32) -> i32 {
    if count<0 { return -1; }
    let (mut a,mut b)=arrays(count as usize,seed);
    let selected=if seed&1==0 { &mut a[..] } else { &mut b[..] };
    for (i,value) in selected.iter_mut().enumerate() { *value=(*value*17+i as i32)&65535; }
    let mut sum=0;
    for i in 0..count as usize { sum=(sum+(a[i]^b[i]))&65535; }
    sum
}

#[unsafe(no_mangle)]
pub extern "C" fn nested(count: i32, seed: i32) -> i32 {
    if count<0 { return -1; }
    let n=count as usize;
    let (a,b)=arrays(n,seed);
    let mut c=vec![0;n];
    for i in 0..n { c[i]=(seed^i as i32)&65535; }
    let selected=if seed&3==0 { &a[..] } else if seed&1==0 { &b[..] } else { &c[..] };
    let mut sum=0;
    for &value in &selected[n/4..] { sum=(sum+value)&65535; }
    sum
}

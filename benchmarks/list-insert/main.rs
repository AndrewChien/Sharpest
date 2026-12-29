fn width(n:i32)->usize{n.clamp(0,256) as usize}
fn value(i:usize,seed:i32)->i32{(i as i32*17).wrapping_add(seed)&65535}
struct Leaf{value:i32}
#[unsafe(no_mangle)]
pub extern "C" fn scalar(n:i32,index:i32,seed:i32)->i32{
    let n=width(n);let index=index.clamp(0,n as i32) as usize;
    let mut values=Vec::with_capacity(n+1);
    #[cfg(observed)] std::hint::black_box(values.as_ptr());
    for i in 0..n{let item=value(i,seed);
        values.push(item);
    }
    #[cfg(observed)] observation::capture(0);
    let item=value(n,seed)^32768;
    values.insert(index,item);
    #[cfg(observed)] observation::capture(1);
    let mut checksum=seed.wrapping_mul(31).wrapping_add(values.len() as i32);
    for v in values.iter(){checksum=checksum.wrapping_mul(31).wrapping_add(*v);}
    checksum
}
#[unsafe(no_mangle)]
pub extern "C" fn scalar_grow(n:i32,index:i32,seed:i32)->i32{
    let n=width(n);let index=index.clamp(0,n as i32) as usize;
    let mut values=Vec::with_capacity(n);
    #[cfg(observed)] std::hint::black_box(values.as_ptr());
    for i in 0..n{let item=value(i,seed);
        values.push(item);
    }
    #[cfg(observed)] observation::capture(0);
    let item=value(n,seed)^32768;
    values.insert(index,item);
    #[cfg(observed)] observation::capture(1);
    let mut checksum=seed.wrapping_mul(31).wrapping_add(values.len() as i32);
    for v in values.iter(){checksum=checksum.wrapping_mul(31).wrapping_add(*v);}
    checksum
}
#[unsafe(no_mangle)]
pub extern "C" fn owned(n:i32,index:i32,seed:i32)->i32{
    let n=width(n);let index=index.clamp(0,n as i32) as usize;
    let mut values=Vec::with_capacity(n+1);
    #[cfg(observed)] std::hint::black_box(values.as_ptr());
    for i in 0..n{let item=Box::new(Leaf{value:value(i,seed)});
        #[cfg(observed)] std::hint::black_box(&*item as *const Leaf);
        values.push(item);
    }
    #[cfg(observed)] observation::capture(0);
    let item=Box::new(Leaf{value:value(n,seed)^32768});
        #[cfg(observed)] std::hint::black_box(&*item as *const Leaf);
    values.insert(index,item);
    #[cfg(observed)] observation::capture(1);
    let mut checksum=seed.wrapping_mul(31).wrapping_add(values.len() as i32);
    for v in values.iter(){checksum=checksum.wrapping_mul(31).wrapping_add(v.value);}
    checksum
}
#[unsafe(no_mangle)]
pub extern "C" fn owned_grow(n:i32,index:i32,seed:i32)->i32{
    let n=width(n);let index=index.clamp(0,n as i32) as usize;
    let mut values=Vec::with_capacity(n);
    #[cfg(observed)] std::hint::black_box(values.as_ptr());
    for i in 0..n{let item=Box::new(Leaf{value:value(i,seed)});
        #[cfg(observed)] std::hint::black_box(&*item as *const Leaf);
        values.push(item);
    }
    #[cfg(observed)] observation::capture(0);
    let item=Box::new(Leaf{value:value(n,seed)^32768});
        #[cfg(observed)] std::hint::black_box(&*item as *const Leaf);
    values.insert(index,item);
    #[cfg(observed)] observation::capture(1);
    let mut checksum=seed.wrapping_mul(31).wrapping_add(values.len() as i32);
    for v in values.iter(){checksum=checksum.wrapping_mul(31).wrapping_add(v.value);}
    checksum
}

#[cfg(observed)]
mod observation{
    use std::alloc::{GlobalAlloc,Layout,System};
    use std::sync::atomic::{AtomicBool,AtomicU64,Ordering::SeqCst};
    static ACTIVE:AtomicBool=AtomicBool::new(false);
    // alloc count, realloc count, free count, initial bytes, resized bytes, live, peak.
    static DATA:[AtomicU64;7]=[const{AtomicU64::new(0)};7];
    static STAGES:[AtomicU64;14]=[const{AtomicU64::new(0)};14];
    pub fn capture(stage:usize){for i in 0..7{STAGES[stage*7+i].store(DATA[i].load(SeqCst),SeqCst);}}
    #[unsafe(no_mangle)] pub extern "C" fn observe_stage(index:u32)->u64{STAGES[index as usize].load(SeqCst)}
    struct Observer;
    #[global_allocator] static ALLOCATOR:Observer=Observer;
    fn allocated(size:usize){let live=DATA[5].fetch_add(size as u64,SeqCst)+size as u64;DATA[6].fetch_max(live,SeqCst);}
    unsafe impl GlobalAlloc for Observer{
        unsafe fn alloc(&self,layout:Layout)->*mut u8{
            let p=unsafe{System.alloc(layout)};
            if !p.is_null()&&ACTIVE.load(SeqCst){DATA[0].fetch_add(1,SeqCst);DATA[3].fetch_add(layout.size() as u64,SeqCst);allocated(layout.size());}
            p
        }
        unsafe fn dealloc(&self,p:*mut u8,layout:Layout){
            if ACTIVE.load(SeqCst){DATA[2].fetch_add(1,SeqCst);DATA[5].fetch_sub(layout.size() as u64,SeqCst);}
            unsafe{System.dealloc(p,layout)};
        }
        unsafe fn realloc(&self,p:*mut u8,layout:Layout,size:usize)->*mut u8{
            let q=unsafe{System.realloc(p,layout,size)};
            if !q.is_null()&&ACTIVE.load(SeqCst){DATA[1].fetch_add(1,SeqCst);DATA[4].fetch_add(size as u64,SeqCst);DATA[5].fetch_sub(layout.size() as u64,SeqCst);allocated(size);}
            q
        }
    }
    #[unsafe(no_mangle)] pub extern "C" fn observe_start(){
        ACTIVE.store(false,SeqCst);for v in &DATA{v.store(0,SeqCst);}ACTIVE.store(true,SeqCst);
    }
    #[unsafe(no_mangle)] pub extern "C" fn observe_stop(){ACTIVE.store(false,SeqCst);}
    #[unsafe(no_mangle)] pub extern "C" fn observe_read(index:u32)->u64{DATA[index as usize].load(SeqCst)}
}

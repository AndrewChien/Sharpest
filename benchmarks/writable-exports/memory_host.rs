// Reuse the exact input parser, buffer checks and native call loop. The timing
// entry point remains an unused function in this module; it is never invoked.
#[allow(dead_code)]
mod reuse {
    include!("hot_host.rs");

    pub mod memory {
        use super::*;

        #[repr(C)]
        struct Counters {
            cb:u32,faults:u32,peak_working:usize,working:usize,peak_paged:usize,paged:usize,
            peak_nonpaged:usize,nonpaged:usize,pagefile:usize,peak_pagefile:usize,private:usize,
        }
        #[link(name="kernel32")]
        unsafe extern "system" {
            fn K32GetProcessMemoryInfo(process:isize,counters:*mut Counters,size:u32)->i32;
        }
        #[derive(Clone,Copy,Default)]
        struct Snapshot {qpc:i64,faults:u32,working:usize,peak_working:usize,private:usize,peak_commit:usize}
        fn snapshot()->Snapshot {
            let size=mem::size_of::<Counters>() as u32;
            let mut c:Counters=unsafe{mem::zeroed()};c.cb=size;
            assert_ne!(unsafe{K32GetProcessMemoryInfo(GetCurrentProcess(),&mut c,size)},0);
            Snapshot{qpc:clock(),faults:c.faults,working:c.working,peak_working:c.peak_working,private:c.private,peak_commit:c.peak_pagefile}
        }
        pub fn run() {
            assert!(cfg!(target_os="windows")&&cfg!(target_arch="x86_64")&&cfg!(target_endian="little"));
            let args:Vec<_>=env::args().collect();assert_eq!(args.len(),6);
            let index:u32=args[3].parse().unwrap();assert!(index<7);
            let role=&args[4];assert!(["control","a","candidate","rust"].contains(&role.as_str()));
            let control=role=="control";assert_eq!(args[1]=="-",control);assert_eq!(clr(),[0;3]);
            let start=clock();let mut snapshots=[Snapshot::default();7];snapshots[0]=snapshot();
            let cases=inputs(&args[2]);snapshots[1]=snapshot();
            let mut pools:Vec<_>=cases.iter().map(|c|Pool::new(c,128)).collect();
            for pool in &mut pools{pool.reset();}
            let pool_bytes:usize=pools.iter().map(|p|p.data.len()*4+p.states.len()*mem::size_of::<State>()).sum();
            // Reserve all report storage before loading any role's DLL.
            let mut values=Vec::<[i32;7]>::with_capacity(300);snapshots[2]=snapshot();
            let module=if control{0}else{
                let path:Vec<_>=args[1].encode_utf16().chain(Some(0)).collect();
                let m=unsafe{LoadLibraryW(path.as_ptr())};assert_ne!(m,0);m
            };
            let addresses=if control{[ptr::null_mut();2]}else{[c"decode",c"encode"].map(|n|unsafe{GetProcAddress(module,n.as_ptr().cast())})};
            assert!(control||addresses.iter().all(|p|!p.is_null()));
            let actual_path=if control{"-".into()}else{module_path(module)};
            let functions=if control{None}else{Some(addresses.map(|p|unsafe{mem::transmute::<*mut (),Kernel>(p)}))};
            snapshots[3]=snapshot();
            for sample in 0..6 {
                for (case,(c,pool)) in cases.iter().zip(&mut pools).enumerate(){
                    pool.reset();
                    if let Some(kernels)=functions{
                        unsafe{batch(kernels[c.kind],c,pool)};
                        let runs=checked(c,pool);
                        assert!(runs.len()==1&&runs[0].0==Checked{state:c.expected,check:0}&&runs[0].1==128,"Complete memory output/state mismatch");
                        values.push([case as i32,sample,c.expected.result,c.expected.written,c.expected.error,0,128]);
                    }
                }
                if sample==0{snapshots[4]=snapshot();}
            }
            assert!(cases.iter().all(|c|bytes(&c.source)==c.original),"Memory input changed");
            std::hint::black_box((&cases,&pools,&values));snapshots[5]=snapshot();
            if !control{assert_ne!(unsafe{FreeLibrary(module)},0);}
            snapshots[6]=snapshot();let end=clock();assert_eq!(clr(),[0;3]);
            // Reporting is outside the observation stages. Peaks are lifetime
            // process counters, not peaks isolated to a particular work interval.
            let host=unsafe{GetModuleHandleW(ptr::null())};
            let stages=["BeforeRead","AfterRead","AfterPools","AfterLoad","AfterWarmup","AfterWork","AfterUnload"];
            let records=snapshots.iter().zip(stages).map(|(s,stage)|format!(
                "{{\"Stage\":{},\"Qpc\":{},\"PageFaultCount\":{},\"WorkingSet\":{},\"PeakWorkingSet\":{},\"PrivateUsage\":{},\"PeakCommit\":{}}}",
                js(stage),s.qpc,s.faults,s.working,s.peak_working,s.private,s.peak_commit)).collect::<Vec<_>>().join(",");
            let report=format!(concat!("{{\"Revision\":1,\"Carrier\":\"Native\",\"Role\":{},\"ProcessIndex\":{},\"PID\":{},\"TID\":{},",
                "\"ProcessCreationFileTime\":{},\"Host\":{},\"HostBase\":{},\"LoopEntry\":{},\"Binary\":{},\"ModuleBase\":{},\"Exports\":{:?},",
                "\"InputPath\":{},\"InputUnchanged\":true,\"PoolAndStateBytes\":{},\"StartQpc\":{},\"EndQpc\":{},\"ClrModuleHandles\":{:?},",
                "\"MemoryApi\":\"K32GetProcessMemoryInfo/PROCESS_MEMORY_COUNTERS_EX\",\"Values\":{:?},\"Snapshots\":[{}]}}"),
                js(role),index,unsafe{GetCurrentProcessId()},unsafe{GetCurrentThreadId()},cpu(false).1,js(&module_path(host)),host,
                batch as *const () as usize,js(&actual_path),module,addresses.map(|p|p as usize),js(&args[2]),pool_bytes,start,end,clr(),values,records);
            let mut file=fs::OpenOptions::new().create_new(true).write(true).open(&args[5]).unwrap();file.write_all(report.as_bytes()).unwrap();
        }

        #[cfg(test)]
        mod tests {
            use super::*;
            #[link(name="kernel32")]
            unsafe extern "system" {
                fn VirtualAlloc(address:*mut u8,size:usize,kind:u32,protection:u32)->*mut u8;
                fn VirtualFree(address:*mut u8,size:usize,kind:u32)->i32;
            }
            #[test]
            fn actual_private_commit_observes_touched_native_pages(){
                assert_eq!(mem::size_of::<Counters>(),80);
                assert_eq!(mem::offset_of!(Counters,working),16);assert_eq!(mem::offset_of!(Counters,private),72);
                let before=snapshot();let size=16*1024*1024;
                let block=unsafe{VirtualAlloc(ptr::null_mut(),size,0x3000,4)};assert!(!block.is_null());
                for at in (0..size).step_by(4096){unsafe{ptr::write_volatile(block.add(at),65)}}
                let live=snapshot();assert_ne!(unsafe{VirtualFree(block,0,0x8000)},0);let released=snapshot();
                assert!(live.private>=before.private+size);assert!(live.working>=before.working);
                assert!(released.private+size<=live.private);assert!(live.peak_commit>=live.private);
                assert!(before.qpc<live.qpc&&live.qpc<released.qpc);
                println!("private commit before/live/released: {}/{}/{}",before.private,live.private,released.private);
            }
        }
    }
}
fn main(){reuse::memory::run();}

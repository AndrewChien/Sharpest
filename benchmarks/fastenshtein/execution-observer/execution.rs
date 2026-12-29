//! Task-local Win64 execution settings. No scheduler events or elapsed-time
//! conversion from cycle counters are inferred by this module.
use std::{io, ptr};

#[repr(C)]
#[derive(Clone, Copy, Debug, Default, PartialEq, Eq)]
pub struct GroupAffinity {
    pub mask: usize,
    pub group: u16,
    pub reserved: [u16; 3],
}

#[repr(C)]
#[derive(Default)]
struct Processor { group: u16, number: u8, reserved: u8 }

#[link(name = "kernel32")]
unsafe extern "system" {
    fn GetCurrentProcess() -> isize;
    fn GetCurrentThread() -> isize;
    fn GetCurrentProcessId() -> u32;
    fn GetCurrentThreadId() -> u32;
    fn GetActiveProcessorGroupCount() -> u16;
    fn GetCurrentProcessorNumberEx(processor: *mut Processor);
    fn GetThreadGroupAffinity(thread: isize, affinity: *mut GroupAffinity) -> i32;
    fn SetThreadGroupAffinity(thread: isize, affinity: *const GroupAffinity, previous: *mut GroupAffinity) -> i32;
    fn GetProcessAffinityMask(process: isize, allowed: *mut usize, system: *mut usize) -> i32;
    fn GetPriorityClass(process: isize) -> u32;
    fn SetPriorityClass(process: isize, class: u32) -> i32;
    fn GetThreadPriority(thread: isize) -> i32;
    fn SetThreadPriority(thread: isize, priority: i32) -> i32;
    fn GetThreadPriorityBoost(thread: isize, disabled: *mut i32) -> i32;
    fn SetThreadPriorityBoost(thread: isize, disabled: i32) -> i32;
    fn GetThreadTimes(thread: isize, created: *mut u64, exit: *mut u64, kernel: *mut u64, user: *mut u64) -> i32;
    fn GetProcessTimes(process: isize, created: *mut u64, exit: *mut u64, kernel: *mut u64, user: *mut u64) -> i32;
    fn QueryThreadCycleTime(thread: isize, cycles: *mut u64) -> i32;
    fn QueryPerformanceCounter(value: *mut i64) -> i32;
    fn QueryPerformanceFrequency(value: *mut i64) -> i32;
    pub fn Sleep(milliseconds: u32);
}

pub type Result<T> = std::result::Result<T, String>;
fn check(ok: i32, api: &str) -> Result<()> {
    if ok == 0 { Err(format!("{api}: {}", io::Error::last_os_error())) } else { Ok(()) }
}
pub fn clock() -> Result<i64> {
    let mut value = 0;
    check(unsafe { QueryPerformanceCounter(&mut value) }, "QueryPerformanceCounter")?;
    Ok(value)
}
pub fn frequency() -> Result<i64> {
    let mut value = 0;
    check(unsafe { QueryPerformanceFrequency(&mut value) }, "QueryPerformanceFrequency")?;
    if value <= 0 { return Err("Nonpositive QPC frequency".into()); }
    Ok(value)
}

#[derive(Clone, Debug, PartialEq, Eq)]
pub struct Settings {
    pub class: u32,
    pub relative_priority: i32,
    pub boost_disabled: i32,
    pub affinity: GroupAffinity,
    pub process_mask: usize,
    pub system_mask: usize,
    pub groups: u16,
}
impl Settings {
    fn json(&self) -> String {
        format!(concat!("{{\"class\":{},\"relative_priority\":{},\"boost_disabled\":{},",
            "\"affinity\":{{\"mask\":{},\"group\":{},\"reserved\":{:?}}},",
            "\"process_mask\":{},\"system_mask\":{},\"groups\":{}}}"),
            self.class, self.relative_priority, self.boost_disabled, self.affinity.mask,
            self.affinity.group, self.affinity.reserved, self.process_mask, self.system_mask, self.groups)
    }
}
#[derive(Clone, Debug)]
pub struct Snapshot {
    pub qpc: [i64; 2],
    pub pid: u32,
    pub tid: u32,
    pub processor: [u16; 2],
    pub settings: Settings,
    pub thread_times: [u64; 4],
    pub process_times: [u64; 4],
    pub cycles: u64,
}
impl Snapshot {
    pub fn json(&self) -> String {
        format!(concat!("{{\"qpc\":{:?},\"pid\":{},\"tid\":{},\"processor\":{:?},",
            "\"settings\":{},\"thread_times\":{:?},\"process_times\":{:?},\"cycles\":{}}}"),
            self.qpc, self.pid, self.tid, self.processor, self.settings.json(),
            self.thread_times, self.process_times, self.cycles)
    }
}
pub fn snapshot() -> Result<Snapshot> {
    let begin = clock()?;
    let process = unsafe { GetCurrentProcess() };
    let thread = unsafe { GetCurrentThread() };
    let class = unsafe { GetPriorityClass(process) };
    if class == 0 { return Err(format!("GetPriorityClass: {}", io::Error::last_os_error())); }
    let relative_priority = unsafe { GetThreadPriority(thread) };
    if relative_priority == i32::MAX { return Err(format!("GetThreadPriority: {}", io::Error::last_os_error())); }
    let mut affinity = GroupAffinity::default();
    let (mut boost_disabled, mut process_mask, mut system_mask) = (0, 0, 0);
    check(unsafe { GetThreadPriorityBoost(thread, &mut boost_disabled) }, "GetThreadPriorityBoost")?;
    check(unsafe { GetThreadGroupAffinity(thread, &mut affinity) }, "GetThreadGroupAffinity")?;
    check(unsafe { GetProcessAffinityMask(process, &mut process_mask, &mut system_mask) }, "GetProcessAffinityMask")?;
    let mut thread_times = [0; 4];
    let mut process_times = [0; 4];
    // FILETIME is two little-endian DWORDs; these u64 slots have sufficient alignment.
    check(unsafe { GetThreadTimes(thread, &mut thread_times[0], &mut thread_times[1], &mut thread_times[2], &mut thread_times[3]) }, "GetThreadTimes")?;
    check(unsafe { GetProcessTimes(process, &mut process_times[0], &mut process_times[1], &mut process_times[2], &mut process_times[3]) }, "GetProcessTimes")?;
    let mut cycles = 0;
    check(unsafe { QueryThreadCycleTime(thread, &mut cycles) }, "QueryThreadCycleTime")?;
    let mut processor = Processor::default();
    unsafe { GetCurrentProcessorNumberEx(&mut processor) };
    Ok(Snapshot { qpc: [begin, clock()?], pid: unsafe { GetCurrentProcessId() },
        tid: unsafe { GetCurrentThreadId() }, processor: [processor.group, processor.number as u16],
        settings: Settings { class, relative_priority, boost_disabled, affinity, process_mask,
            system_mask, groups: unsafe { GetActiveProcessorGroupCount() } }, thread_times, process_times, cycles })
}

#[derive(Clone, Copy)]
pub struct Profile { pub class: u32, pub priority: i32 }
pub fn profile(name: &str) -> Result<Profile> {
    match name {
        "normal" => Ok(Profile { class: 0x20, priority: 0 }),
        "guarded" => Ok(Profile { class: 0x8000, priority: 2 }),
        _ => Err("Expected normal or guarded profile".into()),
    }
}
pub fn active(value: &Snapshot, expected: Profile) -> bool {
    let s = &value.settings;
    s.class == expected.class && s.relative_priority == expected.priority && s.boost_disabled == 1
        && s.affinity == GroupAffinity { mask: 4, group: 0, reserved: [0; 3] }
        && s.groups == 1 && s.process_mask & 4 == 4 && value.processor == [0, 2]
}
pub struct Guard {
    pub original: Snapshot,
    pub applied: Snapshot,
    owns_process: bool,
    restored: bool,
}
impl Guard {
    pub fn enter(expected: Profile, owns_process: bool) -> Result<Self> {
        let original = snapshot()?;
        let s = &original.settings;
        // A primary-group snapshot cannot prove restoration of a default
        // cross-group affinity. Refuse that case before changing anything.
        if s.groups != 1 || s.affinity.group != 0 || s.process_mask & 4 != 4
            || ![0x40, 0x4000, 0x20, 0x8000, 0x80].contains(&s.class)
            || (!owns_process && s.class != expected.class) {
            return Err("Requires single-group Win64 process with CPU2 allowed and ordinary priority class".into());
        }
        let mut guard = Self { applied: original.clone(), original, owns_process, restored: false };
        if owns_process { check(unsafe { SetPriorityClass(GetCurrentProcess(), expected.class) }, "SetPriorityClass")?; }
        check(unsafe { SetThreadPriority(GetCurrentThread(), expected.priority) }, "SetThreadPriority")?;
        check(unsafe { SetThreadPriorityBoost(GetCurrentThread(), 1) }, "SetThreadPriorityBoost")?;
        let desired = GroupAffinity { mask: 4, group: 0, reserved: [0; 3] };
        check(unsafe { SetThreadGroupAffinity(GetCurrentThread(), &desired, ptr::null_mut()) }, "SetThreadGroupAffinity")?;
        guard.applied = snapshot()?;
        if !active(&guard.applied, expected) { return Err("Applied execution settings differ from request".into()); }
        Ok(guard)
    }
    fn restore_settings(&mut self) -> Result<()> {
        let s = &self.original.settings;
        // Attempt every restoration even if an earlier call fails.
        let operations = unsafe { [
            (SetThreadGroupAffinity(GetCurrentThread(), &s.affinity, ptr::null_mut()), "restore affinity"),
            (SetThreadPriorityBoost(GetCurrentThread(), s.boost_disabled), "restore boost"),
            (SetThreadPriority(GetCurrentThread(), s.relative_priority), "restore relative priority"),
            (if self.owns_process { SetPriorityClass(GetCurrentProcess(), s.class) } else { 1 }, "restore process class"),
        ] };
        if let Some((_, name)) = operations.into_iter().find(|(ok, _)| *ok == 0) { return Err(name.into()); }
        Ok(())
    }
    pub fn finish(mut self) -> Result<Snapshot> {
        self.restore_settings()?;
        let value = snapshot()?;
        if value.settings != self.original.settings { return Err("Restored execution settings differ from original".into()); }
        self.restored = true;
        Ok(value)
    }
}
impl Drop for Guard {
    fn drop(&mut self) { if !self.restored { let _ = self.restore_settings(); } }
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn windows_abi_layout() {
        assert_eq!((16, 8), (size_of::<GroupAffinity>(), align_of::<GroupAffinity>()));
        assert_eq!((0, 8, 10), (std::mem::offset_of!(GroupAffinity, mask),
            std::mem::offset_of!(GroupAffinity, group), std::mem::offset_of!(GroupAffinity, reserved)));
        assert_eq!((4, 2), (size_of::<Processor>(), align_of::<Processor>()));
    }
    #[test]
    fn only_declared_profiles() {
        assert_eq!(profile("normal").unwrap().class, 0x20);
        assert_eq!(profile("guarded").unwrap().priority, 2);
        assert!(profile("realtime").is_err());
    }
}

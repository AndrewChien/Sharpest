mod execution;
use execution::{Guard, Result, Snapshot, clock, frequency, profile, snapshot};
use std::{env, hint::black_box, sync::{Arc, atomic::{AtomicBool, Ordering}, mpsc}, thread};

fn step(mut value: u64) -> u64 {
    for _ in 0..256 { value = black_box(value.wrapping_mul(6364136223846793005).wrapping_add(1)); }
    value
}
fn record(original: &Snapshot, applied: &Snapshot, start: &Snapshot, end: &Snapshot,
          restored: &Snapshot, steps: u64, checksum: u64) -> String {
    format!("{{\"original\":{},\"applied\":{},\"start\":{},\"end\":{},\"restored\":{},\"steps\":{},\"checksum\":{}}}",
        original.json(), applied.json(), start.json(), end.json(), restored.json(), steps, checksum)
}
fn run() -> Result<String> {
    if !cfg!(all(target_os = "windows", target_arch = "x86_64", target_endian = "little")) {
        return Err("Requires Windows x86-64 little endian".into());
    }
    let args: Vec<_> = env::args().collect();
    if args.len() != 4 { return Err("observer <normal|guarded> <busy|sleep|competition> <index0..6>".into()); }
    let expected = profile(&args[1])?;
    let mode = args[2].as_str();
    if !["busy", "sleep", "competition"].contains(&mode) { return Err("Unknown control mode".into()); }
    let index: usize = args[3].parse().map_err(|_| "Invalid index")?;
    if index >= 7 { return Err("Invalid index".into()); }
    let freq = frequency()?;
    let guard = Guard::enter(expected, true)?;
    let (original, applied) = (guard.original.clone(), guard.applied.clone());
    let stop = Arc::new(AtomicBool::new(false));
    let (ready_tx, ready_rx) = mpsc::sync_channel(0);
    let (go_tx, go_rx) = mpsc::sync_channel(0);
    let worker_stop = stop.clone();
    let worker = if mode == "competition" { Some(thread::spawn(move || -> Result<String> {
        let guard = Guard::enter(expected, false)?;
        let (original, applied) = (guard.original.clone(), guard.applied.clone());
        ready_tx.send(()).map_err(|_| "Main disconnected")?;
        go_rx.recv().map_err(|_| "Main disconnected")?;
        let start = snapshot()?;
        let (mut steps, mut checksum) = (0u64, 1u64);
        while !worker_stop.load(Ordering::Acquire) {
            checksum = step(checksum); steps += 1;
        }
        let end = snapshot()?;
        let restored = guard.finish()?;
        Ok(record(&original, &applied, &start, &end, &restored, steps, checksum))
    })) } else { None };
    if mode == "competition" { ready_rx.recv().map_err(|_| "Worker disconnected before ready")?; }
    let start = snapshot()?;
    let deadline = start.qpc[1] + freq * 300 / 1000;
    if mode == "competition" { go_tx.send(()).map_err(|_| "Worker disconnected before start")?; }
    // The sleep is part of the complete control window, never subtracted.
    if mode == "sleep" { unsafe { execution::Sleep(200); } }
    let (mut steps, mut checksum) = (0u64, 1u64);
    while clock()? < deadline { checksum = step(checksum); steps += 1; }
    let end = snapshot()?;
    stop.store(true, Ordering::Release);
    let worker_record = match worker {
        Some(handle) => handle.join().map_err(|_| "Worker panicked")??,
        None => "null".into(),
    };
    // Join and worker restoration precede restoration of the process class.
    let restored = guard.finish()?;
    Ok(format!(concat!("{{\"format\":\"FSEX247A\",\"profile\":\"{}\",\"mode\":\"{}\",",
        "\"index\":{},\"frequency\":{},\"duration_ms\":300,\"sleep_ms\":{},\"main\":{},\"worker\":{}}}"),
        args[1], mode, index, freq, if mode == "sleep" { 200 } else { 0 },
        record(&original, &applied, &start, &end, &restored, steps, checksum), worker_record))
}
fn main() {
    match run() {
        Ok(value) => println!("{value}"),
        Err(error) => { eprintln!("{error}"); std::process::exit(1); }
    }
}

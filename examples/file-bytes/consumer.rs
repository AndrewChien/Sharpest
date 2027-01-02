use std::{env, fs, path::Path, process::Command};

fn run(exe: &str, paths: &[&Path], expected: i32) {
    let output = Command::new(exe).args(paths).output().unwrap();
    assert_eq!(output.status.code(), Some(expected), "{output:?}");
    assert!(output.stdout.is_empty());
    assert!(output.stderr.is_empty());
}

fn main() {
    let args: Vec<_> = env::args().collect();
    let exe = &args[1];
    let root = Path::new(&args[2]);
    let input = root.join("来源 中😀 空格.bin");
    let output = root.join("目标 é.bin");
    for size in [0, 257, 8193] {
        let bytes: Vec<u8> = (0..size).map(|i| (i * 37) as u8).collect();
        fs::write(&input, &bytes).unwrap();
        fs::write(&output, vec![0x5a; size + 13]).unwrap();
        run(exe, &[&input, &output], 0);
        assert_eq!(fs::read(&input).unwrap(), bytes);
        assert_eq!(fs::read(&output).unwrap(), bytes);
        // Writing to the source again proves that both file handles were closed.
        run(exe, &[&input, &input], 0);
        assert_eq!(fs::read(&input).unwrap(), bytes);
        run(exe, &[Path::new("--try"), &input, &output], 0);
        assert_eq!(fs::read(&output).unwrap(), bytes);
    }
    fs::remove_file(&output).unwrap();
    run(exe, &[&root.join("missing.bin"), &output], 70);
    assert!(!output.exists());
    run(exe, &[&input, &root.join("missing").join("output.bin")], 70);
    run(exe, &[root, &output], 70);
    run(exe, &[Path::new(""), &output], 70);
    run(exe, &[Path::new("NUL"), &output], 70);
    run(exe, &[Path::new("--try"), &root.join("missing.bin"), &output], 1);
    run(exe, &[Path::new("--try"), &input, &root.join("missing").join("output.bin")], 1);
    run(exe, &[Path::new("--try"), Path::new(""), &output], 1);
    run(exe, &[Path::new("--try"), Path::new("NUL"), &output], 1);
    run(exe, &[], 2);
    println!("ok");
}

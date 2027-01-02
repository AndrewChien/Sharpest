use std::{env, fs, path::Path, process::Command};

fn run(exe: &str, input: &Path, output: &Path, try_mode: bool, expected: i32) {
    let mut command = Command::new(exe);
    if try_mode { command.arg("--try"); }
    let result = command.arg(input).arg(output).output().unwrap();
    assert_eq!(result.status.code(), Some(expected), "{result:?}");
    assert!(result.stdout.is_empty());
    assert!(result.stderr.is_empty());
}

fn normalize(bytes: &[u8]) -> Vec<u8> {
    let text = std::str::from_utf8(bytes).unwrap().strip_prefix('\u{feff}')
        .unwrap_or(std::str::from_utf8(bytes).unwrap());
    let bytes = text.as_bytes();
    let mut output = Vec::new();
    let mut position = 0;
    while position < bytes.len() {
        let start = position;
        while position < bytes.len() && bytes[position] != 10 && bytes[position] != 13 { position += 1; }
        output.extend_from_slice(&bytes[start..position]);
        output.push(10);
        if position < bytes.len() {
            let cr = bytes[position] == 13;
            position += 1;
            if cr && position < bytes.len() && bytes[position] == 10 { position += 1; }
        }
    }
    output
}

fn main() {
    let args: Vec<_> = env::args().collect();
    let exe = &args[1];
    let root = Path::new(&args[2]);
    let input = root.join("按行 来源中😀.txt");
    let output = root.join("按行 目标é.txt");
    let cases = [String::new(), "a".into(), "é".into(), "\r\n\r\n".into(),
        "A中😀\0\rB\nC\r\n尾行".into(), "\u{feff}\u{feff}保留\n".into(),
        format!("{}\r\n{}中😀\n尾行", "x".repeat(4095), "y".repeat(4094)),
        format!("{}\n\n{}\r", "长😀".repeat(2500), "z".repeat(4096))];
    for text in cases {
        for bom in [false, true] {
            let mut bytes = Vec::new();
            if bom { bytes.extend_from_slice(&[239, 187, 191]); }
            bytes.extend_from_slice(text.as_bytes());
            fs::write(&input, &bytes).unwrap();
            for try_mode in [false, true] {
                fs::write(&output, vec![91; bytes.len() + 17]).unwrap();
                run(exe, &input, &output, try_mode, 0);
                assert_eq!(fs::read(&input).unwrap(), bytes);
                assert_eq!(fs::read(&output).unwrap(), normalize(&bytes));
            }
        }
    }
    for bytes in [vec![255], vec![239], vec![239, 187], vec![237, 160, 128],
        vec![239, 187, 191, 244, 144, 128, 128], vec![65, 10, 255, 10]] {
        let expected = if bytes.starts_with(&[65, 10]) { b"A\n".as_slice() } else { b"".as_slice() };
        fs::write(&input, &bytes).unwrap();
        for try_mode in [false, true] {
            run(exe, &input, &output, try_mode, if try_mode { 1 } else { 70 });
            assert_eq!(fs::read(&output).unwrap(), expected);
        }
    }
    run(exe, &root.join("missing.txt"), &output, true, 1);
    run(exe, &root.join("missing.txt"), &output, false, 70);
    fs::write(&input, "中😀").unwrap();
    run(exe, &input, &input, true, 1);
    assert_eq!(fs::read(&input).unwrap(), "中😀".as_bytes());
    assert_eq!(Command::new(exe).status().unwrap().code(), Some(2));
    println!("ok");
}

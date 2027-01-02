use std::{env, fs, path::Path, process::Command};

fn suffix(bytes: &[u8], skip_line: bool) -> &[u8] {
    let bytes = bytes.strip_prefix(&[239, 187, 191]).unwrap_or(bytes);
    if !skip_line { return bytes; }
    let mut end = 0;
    while end < bytes.len() && bytes[end] != 10 && bytes[end] != 13 { end += 1; }
    if end == bytes.len() { return &bytes[end..]; }
    let cr = bytes[end] == 13;
    end += 1;
    if cr && end < bytes.len() && bytes[end] == 10 { end += 1; }
    &bytes[end..]
}

fn run(exe: &str, mode: &str, input: &Path, output: &Path, expected: i32) {
    let result = Command::new(exe).args([mode]).arg(input).arg(output).output().unwrap();
    assert_eq!(result.status.code(), Some(expected), "{mode}: {result:?}");
    assert!(result.stdout.is_empty());
    assert!(result.stderr.is_empty());
}

fn main() {
    let args: Vec<_> = env::args().collect();
    let exe = &args[1];
    let root = Path::new(&args[2]);
    let input = root.join("剩余 来源中😀.txt");
    let output = root.join("剩余 目标é.txt");
    let modes = [("--read", false), ("--try", false), ("--after-line", true), ("--try-after-line", true)];
    let cases = [String::new(), "a".into(), "é".into(), "A中😀\0\rB\nC\r\n尾行".into(),
        "\r\n\r\n".into(), "\u{feff}保留\r\n尾\u{feff}".into(),
        format!("{}\r\n中😀\r\n尾", "x".repeat(4095)),
        format!("{}\r中😀\r尾", "x".repeat(4095)),
        format!("{}中😀\n尾\r\n", "x".repeat(4094)),
        format!("{}\r\n{}\n尾", "长😀".repeat(1200), "余中😀".repeat(1400))];
    for text in cases {
        for bom in [false, true] {
            let mut bytes = Vec::new();
            if bom { bytes.extend_from_slice(&[239, 187, 191]); }
            bytes.extend_from_slice(text.as_bytes());
            fs::write(&input, &bytes).unwrap();
            for (mode, skip_line) in modes {
                fs::write(&output, vec![91; bytes.len() + 17]).unwrap();
                run(exe, mode, &input, &output, 0);
                assert_eq!(fs::read(&output).unwrap(), suffix(&bytes, skip_line), "{mode}");
                assert_eq!(fs::read(&input).unwrap(), bytes);
            }
        }
    }
    for bytes in [vec![255], vec![239], vec![239, 187], vec![237, 160, 128],
        vec![65, 13, 10, 255], vec![255, 10, 65],
        [vec![120; 4095], vec![240, 159, 152]].concat()] {
        fs::write(&input, &bytes).unwrap();
        for (mode, _) in modes {
            fs::write(&output, b"unchanged").unwrap();
            run(exe, mode, &input, &output, if mode.starts_with("--try") { 1 } else { 70 });
            assert_eq!(fs::read(&output).unwrap(), b"unchanged");
        }
    }
    run(exe, "--try", &root.join("missing.txt"), &output, 1);
    run(exe, "--read", &root.join("missing.txt"), &output, 70);
    fs::write(&input, "中😀").unwrap();
    run(exe, "--try", &input, &input, 1);
    assert_eq!(fs::read(&input).unwrap(), "中😀".as_bytes());
    assert_eq!(Command::new(exe).status().unwrap().code(), Some(2));
    run(exe, "--unknown", &input, &output, 2);
    println!("ok");
}

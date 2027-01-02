use std::{env, fs, path::Path, process::Command};

fn run(exe: &str, input: &Path, output: &Path, try_mode: bool, expected: i32) {
    let mut command = Command::new(exe);
    if try_mode { command.arg("--try"); }
    let result = command.arg(input).arg(output).output().unwrap();
    assert_eq!(result.status.code(), Some(expected), "{result:?}");
    assert!(result.stdout.is_empty());
    assert!(result.stderr.is_empty());
}

fn main() {
    let args: Vec<_> = env::args().collect();
    let exe = &args[1];
    let root = Path::new(&args[2]);
    let input = root.join("文本 来源中😀.txt");
    let output = root.join("文本 目标é.txt");
    for text in ["", "A", "é", "abc", "A中😀\0\r\n", "\u{feff}content"] {
        for bom in [false, true] {
            let mut bytes = Vec::new();
            if bom { bytes.extend_from_slice(&[239, 187, 191]); }
            bytes.extend_from_slice(text.as_bytes());
            let expected = std::str::from_utf8(&bytes).unwrap().strip_prefix('\u{feff}')
                .unwrap_or(std::str::from_utf8(&bytes).unwrap());
            fs::write(&input, &bytes).unwrap();
            for try_mode in [false, true] {
                fs::write(&output, vec![91; bytes.len() + 17]).unwrap();
                run(exe, &input, &output, try_mode, 0);
                assert_eq!(fs::read(&input).unwrap(), bytes);
                assert_eq!(fs::read(&output).unwrap(), expected.as_bytes());
            }
        }
    }
    for bytes in [vec![255], vec![239], vec![239, 187], vec![237, 160, 128],
                  vec![239, 187, 191, 244, 144, 128, 128], vec![255, 254, 65, 0]] {
        assert!(std::str::from_utf8(&bytes).is_err());
        fs::write(&input, bytes).unwrap();
        fs::write(&output, b"keep").unwrap();
        run(exe, &input, &output, true, 1);
        run(exe, &input, &output, false, 70);
        assert_eq!(fs::read(&output).unwrap(), b"keep");
    }
    run(exe, &root.join("missing.txt"), &output, true, 1);
    run(exe, &root.join("missing.txt"), &output, false, 70);
    fs::write(&input, "中😀").unwrap();
    run(exe, &input, &root.join("missing").join("output.txt"), true, 1);
    run(exe, &input, &root.join("missing").join("output.txt"), false, 70);
    run(exe, &input, &input, false, 0);
    assert_eq!(fs::read(&input).unwrap(), "中😀".as_bytes());
    assert_eq!(Command::new(exe).status().unwrap().code(), Some(2));
    println!("ok");
}

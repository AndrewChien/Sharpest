use std::{env, fs, path::Path, process::Command};

fn run(exe: &str, mode: &str, path: &Path, text: &str, expected: i32) {
    let result = Command::new(exe).arg(mode).arg(path).arg(text).output().unwrap();
    assert_eq!(result.status.code(), Some(expected), "{result:?}");
    assert!(result.stdout.is_empty());
    assert!(result.stderr.is_empty());
}

fn main() {
    let args: Vec<_> = env::args().collect();
    let exe = &args[1];
    let root = Path::new(&args[2]);
    let path = root.join("缓冲写出 中😀.txt");
    let cases = [String::new(), "A中😀".into(), "\u{feff}原始内容\n".into(),
        "x".repeat(4095), "x".repeat(4096), "x".repeat(4097), "长😀".repeat(2500)];
    for text in cases {
        let expected = [text.as_bytes(), b"\r\ntail\0end"].concat();
        for mode in ["--write", "--try"] {
            fs::write(&path, vec![91; expected.len() + 17]).unwrap();
            run(exe, mode, &path, &text, 0);
            assert_eq!(fs::read(&path).unwrap(), expected);
        }
        for mode in ["--append", "--try-append"] {
            let prefix = [255, 0, 9];
            fs::write(&path, prefix).unwrap();
            run(exe, mode, &path, &text, 0);
            assert_eq!(fs::read(&path).unwrap(), [prefix.as_slice(), &expected].concat());
        }
    }
    fs::remove_file(&path).unwrap();
    run(exe, "--append", &path, "new", 0);
    assert_eq!(fs::read(&path).unwrap(), b"new\r\ntail\0end");
    for invalid in [root.join("missing").join("out.txt"), root.to_path_buf(),
                    Path::new("").to_path_buf(), Path::new("NUL").to_path_buf()] {
        run(exe, "--try", &invalid, "text", 1);
        run(exe, "--write", &invalid, "text", 70);
    }
    run(exe, "--unknown", &path, "text", 2);
    assert_eq!(Command::new(exe).status().unwrap().code(), Some(2));
    println!("ok");
}

const BASES:[usize;5]=[0x200000000000,0x200001000000,0x200002000000,0x200003000000,0x200004000000];
fn fixed_path(path:&str,slot:usize)->String {
    assert!(slot<5);let p=std::path::Path::new(path);
    p.parent().unwrap().join("fixed").join(slot.to_string()).join(p.file_name().unwrap()).to_str().unwrap().to_owned()
}
fn load_order(process:usize,epoch:usize)->[usize;5]{let shift=(process+epoch)%5;std::array::from_fn(|i|(shift+i)%5)}
fn load_fixed(path:&str,slot:usize)->isize {
    let wide:Vec<_>=path.encode_utf16().chain(Some(0)).collect();
    let module=unsafe{LoadLibraryW(wide.as_ptr())};assert_ne!(module,0,"fixed mapping failed: {path}");
    assert_eq!(module as usize,BASES[slot],"no alternate actual module base");module
}

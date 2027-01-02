#[link(name = "reference_exports")]
extern "C" {
    fn accumulate(input: *const i64, total: *mut i64, previous: *mut i64) -> i64;
    fn shared(first: *const i64, second: *const i64) -> i64;
}

fn main() {
    let input = 7i64;
    let mut total = 10i64;
    let mut previous = 0i64;
    unsafe {
        assert_eq!(accumulate(&input, &mut total, &mut previous), 17);
        assert_eq!(total, 17);
        assert_eq!(previous, 10);
        println!("{total} {previous}");
        assert_eq!(shared(&total, &total), 34);
        println!("{}", shared(&total, &total));
    }
}

fn compute(rounds: i32) -> i32 {
    let mut value = 7;
    let mut sum = 0;
    for i in 0..rounds {
        value = (value * 17 + i % 31) % 1009;
        sum = (sum + value) % 65521;
    }
    sum
}

fn main() {
    std::process::exit(compute(5_000_000));
}

use std::slice;

struct ReusableLevenshtein {
    stored: Vec<u16>,
    costs: Vec<i32>,
}

impl ReusableLevenshtein {
    fn new(value: &[u16]) -> Self {
        Self { stored: value.to_vec(), costs: vec![0; value.len()] }
    }

    fn distance_from(&mut self, value: &[u16]) -> i32 {
        let costs = &mut self.costs;
        let stored = &self.stored;
        if costs.is_empty() || costs.len() != stored.len() {
            return value.len() as i32;
        }
        for (i, cost) in costs.iter_mut().enumerate() {
            *cost = i as i32 + 1;
        }
        for (i, &unit) in value.iter().enumerate() {
            let mut cost = i as i32;
            let mut previous_cost = i as i32;
            for j in 0..stored.len() {
                let mut current_cost = cost;
                cost = costs[j];
                if unit != stored[j] {
                    if previous_cost < current_cost { current_cost = previous_cost; }
                    if cost < current_cost { current_cost = cost; }
                    current_cost += 1;
                }
                costs[j] = current_cost;
                previous_cost = current_cost;
            }
        }
        costs[costs.len()-1]
    }
}

unsafe fn input<'a>(pointer: *const u16, length: i32) -> &'a [u16] {
    // Both descriptors are validated before constructing either slice.
    if length == 0 { &[] } else { slice::from_raw_parts(pointer, length as usize) }
}

#[no_mangle]
pub unsafe extern "C" fn check(stored: *const u16, n: i32, query: *const u16, m: i32, expected: i32, rounds: i32) -> i32 {
    if n < 0 || m < 0 || (n > 0 && stored.is_null()) || (m > 0 && query.is_null()) ||
        (stored as usize) % 2 != 0 || (query as usize) % 2 != 0 {
        std::process::exit(70);
    }
    let stored = input(stored, n);
    let query = input(query, m);
    let mut distance = ReusableLevenshtein::new(stored);
    if distance.stored.len() != stored.len() { return 1; }
    for _ in 0..rounds.max(0) {
        if distance.distance_from(query) != expected { return 2; }
        if distance.distance_from(stored) != 0 { return 3; }
        if distance.distance_from(&[]) != n { return 4; }
    }
    0
}

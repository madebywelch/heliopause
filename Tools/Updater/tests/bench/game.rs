//! A game for tests: it runs until a file with the ending `end` lies beside it, two minutes at most.
//! With the ending `bad` it ends with an error.
fn main() {
    let (end, bad) = (std::env::current_exe().unwrap().with_extension("end"), std::env::current_exe().unwrap().with_extension("bad"));
    for _ in 0..1200 { if bad.exists() { std::process::exit(1); } if end.exists() { return; } std::thread::sleep(std::time::Duration::from_millis(100)); }
}

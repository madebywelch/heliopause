//! A game for tests: it runs until a file with the ending `end` lies beside it, two minutes at most.
//! With the ending `bad` it ends with an error. Every start adds a line to `starts`, with what came through the account pipe.
use std::io::{Read, Write};
fn main() {
    let program = std::env::current_exe().unwrap();
    if program.file_name().unwrap() == "Probe" {
        let passed = std::env::args().nth(1).as_deref() == Some("--after") && std::env::var("HELIOPAUSE_PROBE").as_deref() == Ok("1");
        std::fs::write(program.with_extension("result"), if passed { "ok" } else { "missing" }).unwrap();
        return;
    }
    let mut code = String::from("no pipe");
    if std::env::var_os("HELIOPAUSE_GAME_CODE_STDIN").is_some() { code.clear(); std::io::stdin().read_to_string(&mut code).unwrap(); code.insert_str(0, "pipe "); }
    writeln!(std::fs::OpenOptions::new().create(true).append(true).open(program.with_extension("starts")).unwrap(), "{code}").unwrap();
    let (end, bad) = (program.with_extension("end"), program.with_extension("bad"));
    for _ in 0..1200 { if bad.exists() { std::process::exit(1); } if end.exists() { return; } std::thread::sleep(std::time::Duration::from_millis(100)); }
}

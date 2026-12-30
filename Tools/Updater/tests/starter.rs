//! Launchers that replace each other, with the real program and its window, so it needs a screen. Whatever a new one does,
//! the icon opens one that works.
//!   cargo test --features sample --test starter -- --test-threads=1
mod bench;
use base64::{engine::general_purpose::STANDARD as BASE64, Engine};
use bench::*;
use launcher::platform;
use std::{fs, path::PathBuf, process::{Child, Command, Stdio}, time::{Duration, Instant}};

const PROGRAM: &str = if cfg!(windows) { "Heliopause.exe" } else { "Heliopause" };

/// A computer with an icon that never changes, and the launchers that came after it.
struct Seat { b: Bench, icon: PathBuf, open: Vec<Child>, homes: String }
impl Seat {
    fn new(name: &str) -> Seat {
        let b = Bench::new(name);
        let icon = b.root.join("icon").join(PROGRAM);
        fs::create_dir_all(icon.parent().unwrap()).unwrap();
        // The place where it was built, or, on another computer, where somebody put it.
        fs::copy(std::env::var("HELIOPAUSE_PROGRAM").unwrap_or(env!("CARGO_BIN_EXE_Heliopause").into()), &icon).unwrap();
        // Start the upgrade sequence from version 1 regardless of the build under test.
        fs::write(icon.with_extension("number"), "1").unwrap();
        let homes = format!("http://127.0.0.1:{}", b.port);
        Seat { b, icon, open: vec![], homes }
    }
    fn publish(&self, number: u32, fault: &str) {
        let mut files = vec![(PROGRAM, fs::read(&self.icon).unwrap()), ("Heliopause.number", number.to_string().into_bytes())];
        if !fault.is_empty() { files.push(("Heliopause.fault", fault.into())); }
        self.b.publish_launcher(number, &files);
    }
    fn click_with(&mut self, die: Option<&str>) {
        let mut command = Command::new(&self.icon);
        command.env("HELIOPAUSE_HOME", &self.b.root).env("HELIOPAUSE_FEED", &self.homes)
            .env("HELIOPAUSE_KEY", BASE64.encode(self.b.key.verifying_key().to_bytes())).stderr(Stdio::null()).stdout(Stdio::null());
        if let Some(step) = die { command.env("HELIOPAUSE_DIE", step); }
        self.open.push(command.spawn().unwrap());
    }
    fn click(&mut self) { self.click_with(None); }
    /// Programs that run, with the number of the launcher.
    fn running(&mut self) -> Vec<(u32, u32)> {
        let mut found: Vec<(u32, u32)> = self.open.iter_mut().filter_map(|c| c.try_wait().unwrap().is_none().then(|| (1, c.id()))).collect();
        for place in ["a", "b"] {
            let folder = self.b.store.root.join("launcher").join(place);
            let number = fs::read_to_string(folder.join("Heliopause.number")).ok().and_then(|t| t.parse().ok()).unwrap_or(0);
            found.extend(platform::games(&folder).into_iter().map(|id| (number, id)));
        }
        found
    }
    fn turn(&self) -> serde_json::Value { fs::read(self.b.root.join("launcher/turn.json")).ok().and_then(|d| serde_json::from_slice(&d).ok()).unwrap_or_default() }
    fn wait(&mut self, what: &str, mut yes: impl FnMut(&mut Seat) -> bool) {
        let end = Instant::now() + Duration::from_secs(60);
        while !yes(self) {
            assert!(Instant::now() < end, "waited for: {what}. Running: {:?}, {}, {}", self.running(), self.turn(), fs::read_to_string(self.b.root.join("launcher.log")).unwrap_or_default());
            std::thread::sleep(Duration::from_millis(30));
        }
    }
    /// Exactly this one runs, and it reads the feed.
    fn works(&mut self, number: u32) {
        self.wait(&format!("launcher {number}"), |s| { let r = s.running(); r.len() == 1 && r[0].0 == number });
        self.b.host.asked.store(0, std::sync::atomic::Ordering::Relaxed);
        self.wait("a launcher that is good", |s| s.turn()["stage"] != "Opened" && (number == 1 || s.turn()["good"]["number"] == number && s.turn()["stage"] == "Waiting" && s.turn()["doubt"] == 0));
    }
    fn close(&mut self) {
        for (_, id) in self.running() { platform::kill(id); }
        for child in &mut self.open { let _ = child.wait(); }
        self.open.clear();
        self.wait("nobody", |s| s.running().is_empty());
    }
    /// The one that runs brings this number and puts it on trial.
    fn brings(&mut self, number: u32) { self.wait(&format!("launcher {number} to come"), |s| s.turn()["trial"]["number"] == number && s.turn()["stage"] == "Waiting"); }
}
impl Drop for Seat { fn drop(&mut self) { for (_, id) in self.running() { platform::kill(id); } for child in &mut self.open { let _ = child.wait(); } } }

/// A computer where 1 is the icon and 2 came later and is good.
fn seat(name: &str) -> Seat {
    let mut s = Seat::new(name);
    s.publish(2, "");
    s.click();
    s.works(1);
    s.brings(2);
    s.close();
    s.click();
    s.works(2);
    s
}

#[test]
fn a_good_launcher_stays_and_brings_the_next() {
    let mut s = seat("next");
    // A second click while one is open opens no second one.
    s.click();
    std::thread::sleep(Duration::from_millis(3500));
    assert_eq!(s.running().len(), 1);
    s.close();
    // Closed and clicked again at once: the click is not lost.
    for _ in 0..5 {
        s.click();
        s.works(2);
        for (_, id) in s.running() { platform::kill(id); }
    }
    s.close();
    // Three clicks in a row, as people do, open one.
    for _ in 0..3 { s.click(); std::thread::sleep(Duration::from_millis(120)); }
    s.works(2);
    std::thread::sleep(Duration::from_secs(3));
    assert_eq!(s.running().len(), 1);
    s.close();
    for number in 3..6 {
        s.publish(number, "");
        s.click();
        s.works(number - 1);
        s.brings(number);
        s.close();
        s.click();
        s.works(number);
        s.close();
    }
    let names: Vec<_> = fs::read_dir(s.b.root.join("launcher")).unwrap().flatten().map(|e| e.file_name().to_string_lossy().into_owned()).collect();
    assert_eq!(names.len(), 4, "two places, the turn and the sign of life: {names:?}");
}

#[test]
fn one_that_crashes_gets_one_try() {
    let mut s = seat("crash");
    s.close();
    s.publish(3, "crash");
    s.click();
    s.works(2);
    s.brings(3);
    s.close();
    s.click();
    s.wait("the crash", |s| s.turn()["stage"] == "Opened" && s.running().is_empty());
    s.click();
    s.works(2);
    std::thread::sleep(Duration::from_secs(5));
    assert!(s.turn()["trial"].is_null(), "not brought again");
    // Its repair is.
    s.close();
    s.publish(4, "");
    s.click();
    s.works(2);
    s.brings(4);
    s.close();
    s.click();
    s.works(4);
}

#[test]
fn one_that_hangs_is_ended_by_the_next_click() {
    let mut s = seat("hang");
    s.close();
    s.publish(3, "hang");
    s.click();
    s.works(2);
    s.brings(3);
    s.close();
    s.click();
    s.wait("the window", |s| s.turn()["stage"] == "Shown");
    // Impatient clicks do not end it.
    s.click();
    std::thread::sleep(Duration::from_secs(4));
    assert_eq!(s.running().iter().map(|r| r.0).collect::<Vec<_>>(), [3]);
    std::thread::sleep(Duration::from_secs(30));
    s.click();
    s.works(2);
    std::thread::sleep(Duration::from_secs(5));
    assert!(s.turn()["trial"].is_null(), "not brought again");
}

#[test]
fn one_that_cannot_read_the_feed_is_left_after_three_tries() {
    let mut s = seat("blind");
    s.close();
    s.publish(3, "blind");
    for turn in 0..3 {
        s.click();
        s.works(2);
        s.brings(3);
        s.close();
        s.click();
        s.wait("the blind one", |s| s.turn()["stage"] == "Shown" && s.running().len() == 1);
        std::thread::sleep(Duration::from_secs(1));
        assert_eq!(s.turn()["good"]["number"], 2, "{turn}");
        s.close();
    }
    s.click();
    s.works(2);
    std::thread::sleep(Duration::from_secs(5));
    assert!(s.turn()["trial"].is_null(), "not brought again");
}

#[test]
fn a_file_that_was_taken_away_is_missed_by_nobody() {
    let mut s = seat("taken");
    s.close();
    s.publish(3, "");
    s.click();
    s.works(2);
    s.brings(3);
    s.close();
    let place = |s: &Seat, which: &str| s.b.root.join("launcher").join(s.turn()[which]["place"].as_str().unwrap()).join(PROGRAM);
    fs::remove_file(place(&s, "trial")).unwrap();
    s.click();
    s.works(2);
    // Taken away once is not the end of it.
    s.brings(3);
    s.close();
    s.click();
    s.works(3);
    s.close();
    let good = place(&s, "good");
    fs::write(&good, b"half").unwrap();
    s.click();
    s.wait("the one behind the icon", |s| s.running().iter().map(|r| r.0).collect::<Vec<_>>() == [1]);
}

/// It read the feed once and counts as good. From then on it dies at every opening, or it cannot bring the next one.
#[test]
fn a_good_one_that_goes_bad_cannot_keep_the_next_away() {
    for fault in ["late", "stuck"] {
        let mut s = Seat::new(fault);
        s.publish(2, fault);
        s.click();
        s.works(1);
        s.brings(2);
        s.close();
        s.click();
        s.wait("2 to be good", |s| s.turn()["good"]["number"] == 2);
        s.close();
        // Until there is a better one, every second click opens a launcher that stays.
        if fault == "late" {
            let open: Vec<bool> = (0..6).map(|_| { s.click(); std::thread::sleep(Duration::from_secs(5)); let open = !s.running().is_empty(); s.close(); open }).collect();
            assert!(open.windows(2).skip(1).all(|w| w[0] || w[1]), "{open:?}");
        } else { s.click(); s.works(2); s.close(); }
        s.publish(3, "");
        let mut clicks = 0;
        while s.turn()["good"]["number"] != 3 {
            clicks += 1;
            assert!(clicks <= 5, "{fault}: {}", s.turn());
            // Let each launch finish its attempt. A fixed sleep killed a working download on slower systems.
            let armed = s.turn()["trial"]["number"] == 3;
            let log = s.b.root.join("launcher.log");
            let before = fs::metadata(&log).map_or(0, |m| m.len());
            s.click();
            s.wait("a crash, a failed update, a new trial or a working launcher", |s| {
                let turn = s.turn();
                if turn["stage"] != "Waiting" { return false; }
                if turn["good"]["number"] == 3 { return turn["doubt"] == 0; }
                if armed { return false; }
                if turn["trial"]["number"] == 3 || s.running().is_empty() { return true; }
                fault == "stuck" && fs::metadata(&log).is_ok_and(|m| m.len() > before)
            });
            s.close();
        }
        println!("{fault}: 3 is good after {clicks} clicks");
        s.click();
        s.works(3);
    }
}

/// Hotels and hosts have bad days. That says nothing about a launcher.
#[test]
fn a_bad_line_is_not_held_against_a_new_one() {
    let mut s = seat("line");
    s.close();
    s.publish(3, "");
    for _ in 0..4 {
        s.click();
        s.works(2);
        s.brings(3);
        s.close();
        s.b.host.status.store(503, std::sync::atomic::Ordering::Relaxed);
        s.click();
        s.wait("3 without a line", |s| s.turn()["stage"] == "Offline" && s.running().len() == 1);
        s.close();
        s.b.host.status.store(0, std::sync::atomic::Ordering::Relaxed);
    }
    s.click();
    s.works(2);
    s.brings(3);
    s.close();
    s.click();
    s.works(3);
    s.close();
    // A good one stays open without a line, click after click.
    s.b.host.status.store(503, std::sync::atomic::Ordering::Relaxed);
    for _ in 0..4 {
        s.click();
        s.wait("3 without a line", |s| s.running().iter().map(|r| r.0).collect::<Vec<_>>() == [3] && s.turn()["stage"] == "Offline");
        s.wait("little doubt", |s| s.turn()["doubt"].as_u64().unwrap() < 5);
        s.close();
    }
}

#[cfg(unix)]
#[test]
fn one_that_is_held_for_a_moment_is_opened_later() {
    use std::os::unix::fs::PermissionsExt;
    let mut s = seat("moment");
    s.close();
    s.publish(3, "");
    s.click();
    s.works(2);
    s.brings(3);
    s.close();
    let program = s.b.root.join("launcher").join(s.turn()["trial"]["place"].as_str().unwrap()).join(PROGRAM);
    fs::set_permissions(&program, fs::Permissions::from_mode(0o000)).unwrap();
    s.click();
    s.wait("the one behind the icon", |s| s.running().iter().map(|r| r.0).collect::<Vec<_>>() == [1]);
    std::thread::sleep(Duration::from_secs(5));
    s.close();
    fs::set_permissions(&program, fs::Permissions::from_mode(0o755)).unwrap();
    s.click();
    s.works(3);
}

fn real(name: &str) -> Option<PathBuf> { std::env::var_os(name).map(PathBuf::from) }
fn number(program: &PathBuf) -> u32 { String::from_utf8(Command::new(program).arg("--number").output().unwrap().stdout).unwrap().trim().parse().unwrap() }
/// Every file of an app, or the one program. The first is the one that runs.
fn files(program: &std::path::Path) -> Vec<(String, Vec<u8>)> {
    let Some(app) = program.ancestors().find(|p| p.extension().is_some_and(|e| e == "app")) else { return vec![(PROGRAM.into(), fs::read(program).unwrap())] };
    let (mut found, mut open) = (vec![], vec![app.to_path_buf()]);
    while let Some(folder) = open.pop() {
        for path in fs::read_dir(folder).unwrap().map(|e| e.unwrap().path()) {
            if path.is_dir() { open.push(path); } else { found.push((path.strip_prefix(app.parent().unwrap()).unwrap().to_str().unwrap().to_string(), fs::read(&path).unwrap())); }
        }
    }
    found.sort_by_key(|f| !f.0.ends_with("MacOS/Heliopause"));
    found
}
impl Seat {
    /// Puts the real launcher of HELIOPAUSE_BEFORE behind the icon, if there is one.
    fn before(&mut self) {
        let s = self;
        if let Some(before) = real("HELIOPAUSE_BEFORE") {
            let own = s.b.root.join("Downloads");
            for (path, data) in files(&before) {
                let path = own.join(path);
                fs::create_dir_all(path.parent().unwrap()).unwrap();
                // Copied, so that the program keeps the right to run.
                fs::write(&path, data).unwrap();
                platform::program(&path, path.ends_with(PROGRAM)).unwrap();
            }
            s.icon = own.join(&files(&before)[0].0);
        }
    }
    /// The files of the launcher that replaces it.
    fn next(&self) -> Vec<(String, Vec<u8>)> {
        real("HELIOPAUSE_NEXT").map_or_else(|| vec![(PROGRAM.to_string(), fs::read(&self.icon).unwrap()), ("Heliopause.number".into(), b"2".to_vec())], |p| files(&p))
    }
}

/// The feed names no place, so a launcher loads from the address it asked. One that knows only the old address brings the one
/// that asks the new address first, and that one still gets builds from the old address when the new one is gone.
#[test]
fn a_launcher_from_before_the_move_brings_the_one_after_it() {
    use launcher::feed::SYSTEM;
    use std::sync::atomic::Ordering::Relaxed;
    let mut s = Seat::new("moved");
    s.before();
    let next = real("HELIOPAUSE_NEXT").map_or(2, |p| number(&p));
    let new = s.next();
    let (_, launcher) = s.b.publish(next, &new.iter().map(|(p, d)| (p.as_str(), d.clone())).collect::<Vec<_>>());
    let offer = |s: &Seat, build: u32, game: &Files| {
        let (envelope, release) = s.b.publish(build, game);
        s.b.change(&envelope, |feed| { feed.games = [(SYSTEM.to_string(), release)].into(); feed.launchers = [(SYSTEM.to_string(), launcher.clone())].into(); });
    };
    let current = |s: &Seat| fs::read_to_string(s.b.root.join("state.json")).unwrap_or_default();
    offer(&s, 72, &first());
    s.click();
    s.wait("the next launcher on trial", |s| s.turn()["trial"]["number"] == next && s.turn()["stage"] == "Waiting");
    s.close();

    // Two addresses of one bucket.
    let (moved, port) = Host::default().open();
    *moved.files.lock().unwrap() = s.b.host.files.lock().unwrap().clone();
    s.homes = format!("http://127.0.0.1:{port} {}", s.homes);
    s.b.host.asked.store(0, Relaxed);
    s.click();
    s.wait("the next launcher to be good", |s| s.turn()["good"]["number"] == next && s.turn()["doubt"] == 0 && s.running().len() == 1);
    std::thread::sleep(Duration::from_secs(1));
    fs::write(s.b.root.join("press"), "0").unwrap();
    s.wait("the game", |s| current(s).contains("\"current\":\"0072"));
    assert!(moved.asked.load(Relaxed) > 0 && s.b.host.asked.load(Relaxed) == 0, "everything comes from the new address");
    println!("launcher {next} is good and loaded build 0072 from the new address alone");
    s.close();

    offer(&s, 73, &second());
    moved.status.store(503, Relaxed);
    s.click();
    s.wait("the next build from the old address", |s| current(s).contains("\"current\":\"0073"));
    println!("the new address was gone, build 0073 came from the old one");
    s.close();
}

/// Launcher and game in one evening: the one before brings the next, that one starts the game, and the build that came out
/// meanwhile is here when the game ends, without a click. HELIOPAUSE_BEFORE and HELIOPAUSE_NEXT name real launchers with their
/// own numbers, on a Mac the programs inside the apps. That build then closes by itself without a line to the feed, and one
/// button plays the one before. HELIOPAUSE_GAME names sample-game on another computer.
#[test]
fn a_build_that_came_while_playing_is_here_after_the_game() {
    use launcher::feed::{hash, SYSTEM};
    let mut s = Seat::new("played");
    s.before();
    let (first, next) = (number(&s.icon), real("HELIOPAUSE_NEXT").map_or(2, |p| number(&p)));
    assert!(next > first);

    let game = real("HELIOPAUSE_GAME").unwrap_or(env!("CARGO_BIN_EXE_sample-game").into());
    let run = if cfg!(windows) { "Game.exe" } else { "Game.app/Contents/MacOS/Heliopause" };
    let plist = r#"<?xml version="1.0" encoding="UTF-8"?><plist version="1.0"><dict><key>CFBundleIdentifier</key><string>com.madebywelch.heliopause.samplegame</string><key>CFBundleExecutable</key><string>Heliopause</string><key>CFBundlePackageType</key><string>APPL</string></dict></plist>"#;
    let build = |s: &Seat, build: u32| s.b.publish(build, &[(run, fs::read(&game).unwrap()), ("Game.app/Contents/Info.plist", plist.into()), ("Build.txt", build.to_string().into_bytes())]);

    let new = s.next();
    let (_, launcher) = s.b.publish(next, &new.iter().map(|(p, d)| (p.as_str(), d.clone())).collect::<Vec<_>>());
    let offer = |s: &Seat, number: u32| {
        let (envelope, release) = build(s, number);
        s.b.change(&envelope, |feed| { feed.games = [(SYSTEM.to_string(), release)].into(); feed.launchers = [(SYSTEM.to_string(), launcher.clone())].into(); });
    };
    let press = |s: &mut Seat| { std::thread::sleep(Duration::from_secs(1)); fs::write(s.b.root.join("press"), "0").unwrap(); };
    let current = |s: &Seat| fs::read(s.b.root.join("state.json")).ok().and_then(|d| serde_json::from_slice::<serde_json::Value>(&d).ok()).and_then(|v| v["current"].as_str().map(|c| c[..4].to_string())).unwrap_or_default();

    offer(&s, 72);
    s.click();
    s.wait("the next launcher on trial", |s| s.turn()["trial"]["number"] == next && s.turn()["stage"] == "Waiting");
    press(&mut s);
    s.wait("the first build", |s| current(s) == "0072");
    println!("launcher {first} brought launcher {next} and build 0072");
    s.close();
    s.click();
    s.wait("the next launcher to be good", |s| s.turn()["good"]["number"] == next && s.turn()["doubt"] == 0 && s.running().len() == 1);
    let place = s.b.root.join("launcher").join(s.turn()["good"]["place"].as_str().unwrap());
    let ids = platform::games(&place);
    assert_eq!(ids.len(), 1, "the launcher that runs is the new one");
    let program = place.join(&new[0].0);
    assert!(number(&program) == next && hash(&fs::read(&program).unwrap()) == hash(&new[0].1));
    println!("launcher {next} replaced launcher {first}");

    press(&mut s);
    let builds = s.b.store.root.join("builds");
    s.wait("the game", |_| !platform::games(&builds).is_empty());
    std::thread::sleep(Duration::from_secs(4));
    offer(&s, 73);
    s.b.host.asked.store(0, std::sync::atomic::Ordering::Relaxed);
    std::thread::sleep(Duration::from_secs(12));
    assert_eq!((s.b.host.asked.load(std::sync::atomic::Ordering::Relaxed), current(&s).as_str()), (0, "0072"), "nothing is asked while somebody plays");
    assert!(!platform::games(&builds).is_empty());
    let folder = fs::read_dir(&builds).unwrap().flatten().map(|e| e.path()).find(|p| p.is_dir()).unwrap();
    fs::write(folder.join(run).with_extension("end"), "").unwrap();
    s.wait("the end of the game", |_| platform::games(&builds).is_empty());
    let ended = Instant::now();
    // Far less than the five minutes of the clock, so it was the end of the game.
    s.wait("the build that came meanwhile", |s| current(s) == "0073");
    println!("build 0073 is here {:.1} s after the game", ended.elapsed().as_secs_f64());
    assert_eq!(platform::games(&place), ids, "the launcher stayed open");

    let program = |s: &Seat| { let v: serde_json::Value = serde_json::from_slice(&fs::read(s.b.root.join("state.json")).unwrap()).unwrap(); builds.join(v["current"].as_str().unwrap()).join(run) };
    let old = folder.join(run);
    fs::remove_file(old.with_extension("end")).unwrap();
    press(&mut s);
    s.wait("the new build", |_| !platform::games(&builds).is_empty());
    std::thread::sleep(Duration::from_secs(2));
    let host = s.b.host.clone();
    host.status.store(503, std::sync::atomic::Ordering::Relaxed);
    host.asked.store(0, std::sync::atomic::Ordering::Relaxed);
    fs::write(program(&s).with_extension("bad"), "").unwrap();
    s.wait("the look after the crash", |_| platform::games(&builds).is_empty() && host.asked.load(std::sync::atomic::Ordering::Relaxed) > 0);
    std::thread::sleep(Duration::from_secs(3));
    if let Some(picture) = real("HELIOPAUSE_PICTURE") { fs::copy(&picture, picture.with_extension("crash.png")).unwrap(); }
    press(&mut s);
    s.wait("a game after the button", |_| !platform::games(&builds).is_empty());
    assert_eq!((current(&s).as_str(), program(&s)), ("0072", old.clone()), "the button plays the build before");
    println!("build 0073 closed by itself, the button played build 0072");
    host.status.store(0, std::sync::atomic::Ordering::Relaxed);
    host.asked.store(0, std::sync::atomic::Ordering::Relaxed);
    std::thread::sleep(Duration::from_secs(9));
    fs::write(old.with_extension("end"), "").unwrap();
    s.wait("the look after the build before", |_| platform::games(&builds).is_empty() && host.asked.load(std::sync::atomic::Ordering::Relaxed) > 0);
    std::thread::sleep(Duration::from_secs(3));
    assert_eq!(current(&s), "0072", "the bad build does not come back");
    print!("{}", fs::read_to_string(s.b.root.join("launcher.log")).unwrap_or_default());
}

/// The real way of a Mac: apps, one of them in the folder for downloads, and the icon that the launcher makes itself.
#[cfg(target_os = "macos")]
#[test]
fn the_icon_is_there_whole_and_comes_back() {
    use launcher::feed::SYSTEM;
    const APP: &str = "Heliopause Launcher.app";
    const RUN: &str = "Contents/MacOS/Heliopause";
    const PLIST: &str = r#"<?xml version="1.0" encoding="UTF-8"?><plist version="1.0"><dict><key>CFBundleIdentifier</key><string>com.madebywelch.heliopause.test</string><key>CFBundleExecutable</key><string>Heliopause</string><key>CFBundlePackageType</key><string>APPL</string></dict></plist>"#;
    let app = |at: &std::path::Path, number: u32| {
        let app = at.join(APP);
        fs::create_dir_all(app.join("Contents/MacOS")).unwrap();
        fs::copy(std::env::var("HELIOPAUSE_PROGRAM").unwrap_or(env!("CARGO_BIN_EXE_Heliopause").into()), app.join(RUN)).unwrap();
        // Another seal makes another program of it.
        assert!(Command::new("/usr/bin/codesign").args(["-f", "-s", "-", "-i", &format!("launcher{number}")]).arg(app.join(RUN)).stderr(Stdio::null()).status().unwrap().success());
        fs::write(app.join(RUN).with_extension("number"), number.to_string()).unwrap();
        fs::write(app.join("Contents/Info.plist"), PLIST).unwrap();
        app
    };
    // Some Mac sessions accept open but discard both --args and --env. Without
    // HELIOPAUSE_HOME the restarted launcher would use the user's real folder.
    {
        let b = Bench::new("open");
        let probe = b.root.join("Probe.app");
        let program = probe.join("Contents/MacOS/Probe");
        fs::create_dir_all(program.parent().unwrap()).unwrap();
        fs::copy(real("HELIOPAUSE_GAME").unwrap_or(env!("CARGO_BIN_EXE_sample-game").into()), &program).unwrap();
        fs::write(probe.join("Contents/Info.plist"), PLIST.replace("Heliopause", "Probe").replace(".test", ".probe")).unwrap();
        let status = Command::new("/usr/bin/open").args(["--env", "HELIOPAUSE_PROBE=1", "-n"]).arg(probe).args(["--args", "--after"]).status().unwrap();
        let end = Instant::now() + Duration::from_secs(10);
        let result = program.with_extension("result");
        while status.success() && !result.metadata().is_ok_and(|m| m.len() > 0) && Instant::now() < end { std::thread::sleep(Duration::from_millis(30)); }
        assert!(fs::read_to_string(result).is_ok_and(|s| s == "ok"),
            "Mac icon test requires LaunchServices to pass open --env and --args. Run Tools/Updater/test.sh from a logged-in Mac desktop or on Studio apm1.");
    }
    for newer in [false, true] {
        let mut s = Seat::new(if newer { "app2" } else { "app" });
        let down = s.b.root.join("Downloads");
        let one = app(&down, 1);
        let icon = s.b.root.join("Applications").join(APP);
        let same = |a: &std::path::Path, b: &std::path::Path| fs::read(b.join(RUN)).is_ok_and(|b| b == fs::read(a.join(RUN)).unwrap());
        let (_, game) = s.b.publish(72, &first());
        let two = app(&s.b.root.join("made"), 2);
        let inside = |name: &str| format!("{APP}/Contents/{name}");
        let (envelope, next) = s.b.publish(2, &[(&inside("MacOS/Heliopause"), fs::read(two.join(RUN)).unwrap()), (&inside("MacOS/Heliopause.number"), b"2".to_vec()), (&inside("Info.plist"), PLIST.into())]);
        s.b.change(&envelope, |feed| {
            feed.games = [(SYSTEM.to_string(), game)].into();
            // With this the one from the internet is replaced before anything is installed, and the new one makes the icon.
            if newer { feed.needs = 2; feed.launchers.insert(SYSTEM.into(), next); }
        });
        s.icon = one.join(RUN);
        s.click();
        if newer { s.wait("launcher 2", |s| s.turn()["good"]["number"] == 2 && s.turn()["doubt"] == 0); }
        // Half an app, as a copy that broke off left it.
        fs::create_dir_all(icon.join("Contents/MacOS")).unwrap();
        fs::write(s.b.root.join("press"), "Install").unwrap();
        s.wait("the game", |s| fs::read_to_string(s.b.root.join("state.json")).is_ok_and(|t| t.contains("\"current\":\"")));
        let maker = if newer { &two } else { &one };
        assert!(same(maker, &icon));
        s.close();
        // Taken away, and brought back by any launcher that opens.
        fs::remove_dir_all(&icon).unwrap();
        s.click();
        s.wait("the icon again", |_| same(maker, &icon));
        std::thread::sleep(Duration::from_secs(1));
        s.close();
        // A newer one from the internet takes its place, an older one does not.
        for (number, takes) in [(5, true), (1, false)] {
            let other = app(&down.join(number.to_string()), number);
            let before = fs::read(icon.join(RUN)).unwrap();
            s.icon = other.join(RUN);
            s.click();
            std::thread::sleep(Duration::from_secs(6));
            s.close();
            if takes { assert!(same(&other, &icon)); } else { assert!(fs::read(icon.join(RUN)).unwrap() == before, "an older download replaced a newer icon"); }
        }
        assert_eq!(fs::read_dir(s.b.root.join("Applications")).unwrap().count(), 1, "nothing is left over");
        // Even without a program, a bundle with a file in it belongs to somebody else.
        fs::remove_dir_all(&icon).unwrap();
        fs::create_dir_all(icon.join("Contents/MacOS")).unwrap();
        let foreign = icon.join("Contents/Info.plist");
        fs::write(&foreign, "another app").unwrap();
        let alternate = icon.with_file_name("Heliopause Updater.app");
        s.click();
        s.wait("the second icon", |_| alternate.join(RUN).is_file());
        s.close();
        assert_eq!(fs::read_to_string(foreign).unwrap(), "another app");
        assert!(!icon.join(RUN).exists());
    }
}

/// Only on a computer made for tests: it writes to the desktop, the start menu and the list of installed apps.
#[cfg(windows)]
#[test]
fn the_icon_holds_up_nothing_and_comes_back() {
    if std::env::var_os("HELIOPAUSE_PROGRAM").is_none() { return; }
    let mut s = Seat::new("shortcut");
    let (envelope, game) = s.b.publish(72, &first());
    s.b.change(&envelope, |feed| feed.games = [(launcher::feed::SYSTEM.to_string(), game)].into());
    let desk = platform::desktop().join("Heliopause.lnk");
    let menu = PathBuf::from(std::env::var_os("APPDATA").unwrap()).join("Microsoft\\Windows\\Start Menu\\Programs\\Heliopause.lnk");
    let _ = (fs::remove_file(&desk), fs::remove_file(&menu));
    // The desktop does not take the shortcut.
    fs::create_dir_all(desk.join("full")).unwrap();
    let behind = s.b.root.join(PROGRAM);
    s.click();
    std::thread::sleep(Duration::from_secs(5));
    fs::write(s.b.root.join("press"), "0").unwrap();
    s.wait("the game", |s| fs::read_to_string(s.b.root.join("state.json")).is_ok_and(|t| t.contains("\"current\":\"")));
    assert!(fs::read_to_string(s.b.root.join("launcher.log")).unwrap().contains("Icon: "));
    assert!(menu.is_file() && fs::read(&behind).unwrap() == fs::read(&s.icon).unwrap());
    s.close();
    fs::remove_dir_all(&desk).unwrap();
    // The scanner takes the launcher behind the shortcuts.
    fs::remove_file(&behind).unwrap();
    s.click();
    s.wait("all of it again", |_| behind.is_file() && desk.is_file());
    std::thread::sleep(Duration::from_secs(1));
    s.close();
    // Somebody does not want it on the desktop.
    fs::remove_file(&desk).unwrap();
    s.click();
    std::thread::sleep(Duration::from_secs(5));
    s.close();
    assert!(!desk.exists());
}

#[cfg(unix)]
#[test]
fn folders_nobody_may_write_to() {
    use std::os::unix::fs::PermissionsExt;
    let mode = |path: PathBuf, m| fs::set_permissions(path, fs::Permissions::from_mode(m)).unwrap();
    let mut s = Seat::new("rights");
    // The icon lies in a folder of the administrator.
    mode(s.b.root.join("icon"), 0o555);
    s.publish(2, "");
    s.click();
    s.works(1);
    s.brings(2);
    s.close();
    // What cannot be written down, as on a full disk, is not tried.
    mode(s.b.root.join("launcher"), 0o555);
    s.click();
    s.wait("the one behind the icon", |s| s.running().iter().map(|r| r.0).collect::<Vec<_>>() == [1]);
    std::thread::sleep(Duration::from_secs(1));
    s.close();
    mode(s.b.root.join("launcher"), 0o755);
    s.click();
    s.works(2);
    s.close();
    mode(s.b.root.join("icon"), 0o755);
}

/// The power goes off at every single step of bringing, opening and proving a launcher.
#[test]
fn power_loss_at_every_step() {
    let mut s = seat("power");
    s.close();
    // How long a launcher takes until it is good, on this computer.
    let begin = Instant::now();
    s.click();
    s.wait("launcher 2", |s| s.running().iter().map(|r| r.0).collect::<Vec<_>>() == [2] && s.turn()["stage"] == "Waiting");
    let pace = begin.elapsed();
    s.close();
    let mut number = 3;
    s.publish(number, "");
    let mut deaths = 0;
    for (who, steps) in [("starter", 4), ("opened", 11)] {
        for at in 0..steps {
            // Twice each: with something new to bring, and with something new to open.
            for _ in 0..2 {
                s.click_with(Some(&format!("{who} {at}")));
                let end = Instant::now() + (pace * 3).max(Duration::from_secs(4));
                std::thread::sleep(Duration::from_millis(200));
                while Instant::now() < end && !s.running().is_empty() { std::thread::sleep(Duration::from_millis(30)); }
                let died = s.running().is_empty();
                deaths += died as u32;
                s.close();
                let after = s.turn();
                s.click();
                let mut same = (0, Instant::now());
                s.wait("one that works", |s| {
                    let running = s.running();
                    if running.len() != 1 || running[0].1 != same.0 { same = (running.first().map_or(0, |r| r.1), Instant::now()); }
                    running.len() == 1 && same.1.elapsed() > pace.max(Duration::from_millis(1200)) && s.turn()["stage"] == "Waiting" && (running[0].0 == 1 || s.turn()["doubt"] == 0)
                });
                let now = s.running()[0].0;
                println!("{who} {at}: {}, then stage {} good {} trial {}. The next click opens {now}", if died { "died" } else { "lived" }, after["stage"], after["good"]["number"], after["trial"]["number"]);
                s.close();
                // Always something new to bring.
                let turn = s.turn();
                if turn["good"]["number"] == number || turn["fails"].as_object().unwrap().keys().any(|k| k.starts_with(&format!("{number:04}"))) { number += 1; s.publish(number, ""); }
            }
        }
    }
    println!("{deaths} deaths, a launcher takes {pace:?}");
    assert!(deaths >= 15 && number > 8, "{deaths} deaths, and launchers still came through up to {number}");
}

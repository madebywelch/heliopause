//! Everything a bad day can bring: a host that lies, breaks off and goes silent, a full disk, a folder nobody may write to,
//! two launchers, and a launcher that is killed a few hundred times at any moment. The game must never be broken.
mod bench;
use bench::*;
use launcher::{download::{Download, State, Why}, feed::*, platform, store, trouble::{Kind, Trouble}};
use std::{collections::BTreeMap, fs, path::Path, process::{Command, Stdio}, sync::{atomic::{AtomicU64, Ordering::Relaxed}, Arc, Mutex}, time::{Duration, Instant}};

fn soon(what: &str, mut yes: impl FnMut() -> bool) { let end = Instant::now() + Duration::from_secs(40); while !yes() { assert!(Instant::now() < end, "waited for: {what}"); std::thread::sleep(Duration::from_millis(5)); } }

#[test]
fn comes_through_a_storm() {
    let b = Bench::new("storm");
    b.host.storm.store(30, Relaxed);
    b.host.speed.store(20_000_000, Relaxed);
    let mut files = first();
    files.push(("Game_Data/huge.assets", noise(50, 12_000_000)));
    b.publish(72, &files);
    let download = Arc::new(Download::new(b.net.clone()));
    let watcher = download.clone();
    let watch = std::thread::spawn(move || { let mut most = 0; loop { let s = watcher.progress(); most = most.max(s.speed); if s.state == State::Done { return most; } std::thread::sleep(Duration::from_millis(20)); } });
    // Only the feed itself is asked for once. The engine asks again after ten seconds.
    while !b.update(&download).unwrap_or(false) {}
    b.plays(72, &files);
    let most = watch.join().unwrap();
    assert!(most > 1_000_000 && most < 60_000_000, "{most} bytes a second through a line of 20,000,000");
    for build in 73..78 {
        for at in 0..10 { files[4].1.splice(at * 1_200_000..at * 1_200_000 + 100, noise(build * 10 + at as u32, 50_000)); }
        b.publish(build, &files);
        while !b.update(&download).unwrap_or(false) {}
        b.plays(build, &files);
    }
    let faults = b.host.faults.lock().unwrap().clone();
    println!("{faults:?}");
    assert_eq!(faults.len(), 10, "{faults:?}");
}

#[test]
fn a_login_page_is_not_the_game() {
    let b = Bench::new("hotel");
    b.publish(72, &first());
    b.host.hotel.store(true, Relaxed);
    let (host, download) = (b.host.clone(), Arc::new(Download::new(b.net.clone())));
    let watcher = download.clone();
    let hand = std::thread::spawn(move || {
        soon("a word about the login", || watcher.progress().trouble.is_some_and(|t| t.kind == Kind::Login));
        host.hotel.store(false, Relaxed);
    });
    b.update(&download).unwrap();
    hand.join().unwrap();
    b.plays(72, &first());
}

/// What a computer finds after it slept, or after it changed from one Wi-Fi to another: lines that are open and dead.
#[test]
fn a_silent_line_is_given_up() {
    let b = Bench::new("silent");
    b.publish(72, &first());
    b.host.silent.store(3, Relaxed);
    let begin = Instant::now();
    b.go().unwrap();
    b.plays(72, &first());
    let elapsed = begin.elapsed();
    soon("three closed connections", || b.host.silent_waits.lock().unwrap().len() == 3);
    let waits = b.host.silent_waits.lock().unwrap();
    println!("Update and verification {elapsed:?}, silent connections {waits:?}");
    assert!(waits.iter().all(|&wait| wait < Duration::from_secs(40)), "silent connections {waits:?}");
}

#[test]
fn waits_as_long_as_the_host_asks() {
    let b = Bench::new("busy");
    b.publish(72, &first());
    for status in [403, 429, 500, 503] {
        b.host.status.store(status, Relaxed);
        let trouble = b.go().unwrap_err();
        assert!(trouble.kind == Kind::NoAnswer && trouble.passes(), "{status}");
    }
    // Afterwards the feed is there and everything else is not, for a while.
    b.host.status.store(0, Relaxed);
    let envelope = b.net.feed().unwrap();
    let release = b.store.offer(&open(&envelope, &b.store.keys).unwrap(), false).unwrap().unwrap();
    b.host.status.store(503, Relaxed);
    b.host.asked.store(0, Relaxed);
    let host = b.host.clone();
    let hand = std::thread::spawn(move || { std::thread::sleep(Duration::from_secs(6)); let asked = host.asked.load(Relaxed); host.status.store(0, Relaxed); asked });
    Download::new(b.net.clone()).start(&release, &b.store.builds().join(format!("{}.part", store::id(&release)))).unwrap();
    let asked = hand.join().unwrap();
    assert!((2..=8).contains(&asked), "asked {asked} times in six seconds");
}

#[test]
fn a_build_that_was_cleared_away_gives_way_to_a_newer_one() {
    let b = Bench::new("cleared");
    b.publish(72, &first());
    b.go().unwrap();
    b.publish(73, &second());
    b.host.files.lock().unwrap().remove("pack-73.bin");
    assert!(b.go().unwrap_err().kind == Kind::Gone, "and the engine asks for the feed again");
    b.plays(72, &first());
    let mut third = second();
    third[4].1 = noise(5, 200_000);
    third[1].1 = first()[1].1.clone();
    third[2].1 = first()[2].1.clone();
    b.publish(74, &third);
    b.go().unwrap();
    b.plays(74, &third);
}

#[test]
fn starts_over_when_asked() {
    let b = Bench::new("over");
    b.publish(72, &first());
    b.host.cut.store(3_000_000, Relaxed);
    let download = Arc::new(Download::new(b.net.clone()));
    let closer = download.clone();
    let hand = std::thread::spawn(move || { soon("a line that is gone", || closer.progress().trouble.is_some()); closer.cancel(); });
    assert_eq!(b.update(&download).unwrap_err().kind, Kind::Stopped);
    hand.join().unwrap();
    let part = fs::read_dir(b.store.builds()).unwrap().flatten().map(|e| e.path()).find(|p| p.extension().is_some_and(|e| e == "part")).unwrap();
    download.forget(&part).unwrap();
    assert_eq!(fs::read_dir(b.store.builds()).unwrap().count(), 0);
    b.host.cut.store(0, Relaxed);
    b.sent();
    b.update(&download).unwrap();
    b.plays(72, &first());
    assert!(b.sent() > 5_200_000);
    download.forget(&b.store.current().unwrap().folder).unwrap();
    b.plays(72, &first());
}

#[test]
fn a_pause_closes_the_lines() {
    let b = Bench::new("quiet");
    b.publish(72, &[("Game.exe", noise(8, 30_000_000))]);
    b.host.speed.store(10_000_000, Relaxed);
    let download = Arc::new(Download::new(b.net.clone()));
    let hand = download.clone();
    let host = b.host.clone();
    let watch = std::thread::spawn(move || {
        soon("some megabytes", || hand.progress().done > 3_000_000);
        hand.pause(Why::Asked);
        std::thread::sleep(Duration::from_millis(1500));
        let before = (host.sent.load(Relaxed), hand.progress().done);
        std::thread::sleep(Duration::from_millis(1000));
        assert_eq!((host.sent.load(Relaxed), hand.progress().done), before);
        assert_eq!((hand.progress().state, hand.progress().speed), (State::Paused, 0));
        hand.resume(Why::Asked);
    });
    b.update(&download).unwrap();
    watch.join().unwrap();
    b.plays(72, &[("Game.exe", noise(8, 30_000_000))]);
    // What was on its way when the pause began is sent twice, no more.
    assert!(b.sent() < 36_000_000);
}

/// The buttons themselves: install, pause, start over. Not on Windows, where installing puts icons on the desktop.
#[cfg(unix)]
#[test]
fn the_window_can_start_over() {
    use launcher::{engine::Engine, view::{Action, Phase}};
    let b = Bench::new("buttons");
    let files = [("Game.exe", noise(9, 20_000_000))];
    b.publish(72, &files);
    b.host.speed.store(8_000_000, Relaxed);
    let engine = Engine::start(b.store.clone(), b.net.clone(), false, || {});
    soon("the offer", || engine.look().offered.is_some() && engine.look().phase == Phase::Idle);
    engine.act(Action::Install);
    soon("some megabytes", || matches!(engine.look().phase, Phase::Loading { done, speed, .. } if done > 6_000_000 && speed > 1_000_000));
    engine.act(Action::Pause);
    soon("a pause", || matches!(engine.look().phase, Phase::Paused { .. }));
    engine.act(Action::StartOver);
    soon("the beginning", || matches!(engine.look().phase, Phase::Loading { done, total, .. } if done < 3_000_000 && total > 19_000_000));
    assert!(engine.look().trouble.is_none() && !engine.look().paused);
    soon("the game", || engine.look().installed == Some(72));
    b.plays(72, &files);
    assert!(b.sent() > 25_000_000);
}

#[cfg(unix)]
#[test]
fn a_folder_nobody_may_write_to_is_named() {
    use std::os::unix::fs::PermissionsExt;
    let b = Bench::new("locked");
    b.publish(72, &first());
    b.go().unwrap();
    b.publish(73, &second());
    let mode = |m| fs::set_permissions(b.store.builds(), fs::Permissions::from_mode(m)).unwrap();
    mode(0o555);
    let trouble = b.go().unwrap_err();
    mode(0o755);
    assert_eq!(trouble.kind, Kind::NoWrite, "{}", trouble.detail);
    b.plays(72, &first());
    b.go().unwrap();
    b.plays(73, &second());
}

/// A disk of its own, 300 MB large.
#[cfg(target_os = "macos")]
#[test]
fn a_full_disk_is_named_and_harms_nothing() {
    let b = Bench::new("full");
    let (image, disk) = (b.root.join("disk.dmg"), b.root.join("disk"));
    let tool = |words: &[&str]| assert!(Command::new("/usr/bin/hdiutil").args(words).stdout(Stdio::null()).status().unwrap().success(), "{words:?}");
    tool(&["create", "-size", "300m", "-fs", "APFS", "-volname", "small", image.to_str().unwrap()]);
    tool(&["attach", image.to_str().unwrap(), "-nobrowse", "-mountpoint", disk.to_str().unwrap()]);
    struct Away(String);
    impl Drop for Away { fn drop(&mut self) { let _ = Command::new("/usr/bin/hdiutil").args(["detach", "-force", &self.0]).stdout(Stdio::null()).status(); } }
    let _away = Away(disk.to_str().unwrap().into());
    let small = store::Store::new(disk.join("home"), b.store.keys.clone(), "test").unwrap();
    let go = |download: &Download| {
        let envelope = b.net.feed()?;
        let Some(release) = small.offer(&open(&envelope, &small.keys)?, false)? else { return Ok(false) };
        download.start(&release, &small.builds().join(format!("{}.part", store::id(&release))))?;
        small.commit(&release, &envelope).map(|_| true)
    };
    let whole = |build: u32, files: &[(&str, Vec<u8>)]| {
        let now = small.current().unwrap();
        assert_eq!(now.release.build, build);
        for (path, data) in files { assert!(fs::read(now.folder.join(path)).unwrap() == *data); }
    };
    b.publish(72, &first());
    go(&Download::new(b.net.clone())).unwrap();

    // Said before the first piece is loaded, with the room that is missing.
    let mut large = first();
    large.push(("Game_Data/large.bin", noise(20, 120_000_000)));
    b.publish(73, &large);
    b.sent();
    let trouble = go(&Download::new(b.net.clone())).unwrap_err();
    assert!(trouble.kind == Kind::DiskFull && trouble.missing > 10_000_000 && trouble.missing < 60_000_000, "{trouble:?}");
    assert!(b.sent() < 100_000);

    // Somebody else fills the disk while the download runs.
    large[4].1.truncate(40_000_000);
    b.publish(74, &large);
    b.host.speed.store(15_000_000, Relaxed);
    let download = Arc::new(Download::new(b.net.clone()));
    let watcher = download.clone();
    let filler = disk.join("films");
    let hand = std::thread::spawn({ let filler = filler.clone(); move || {
        soon("some megabytes", || watcher.progress().state == State::Loading && watcher.progress().done > 5_000_000);
        use std::io::Write;
        let mut file = fs::File::create(filler).unwrap();
        while file.write_all(&[1; 1 << 20]).is_ok() {}
        while file.write_all(&[1; 4096]).is_ok() {}
    } });
    let trouble = go(&download).unwrap_err();
    hand.join().unwrap();
    assert_eq!(trouble.kind, Kind::DiskFull, "{}", trouble.detail);
    whole(72, &first());
    fs::remove_file(filler).unwrap();
    b.host.speed.store(0, Relaxed);
    go(&download).unwrap();
    whole(74, &large);
}

#[test]
fn only_one_launcher_works_in_a_folder() {
    let root = std::env::temp_dir().join(format!("heliopause-lock-{}", std::process::id()));
    fs::create_dir_all(&root).unwrap();
    let first = platform::lock(&root).unwrap();
    assert!(first.is_some() && platform::lock(&root).unwrap().is_none());
    drop(first);
    // A launcher that was killed leaves no lock behind.
    let mut child = child("holds_the_lock", &[("HELIOPAUSE_ROOT", root.to_str().unwrap())]);
    soon("the other one", || root.join("held").exists());
    assert!(platform::lock(&root).unwrap().is_none());
    child.kill().unwrap();
    child.wait().unwrap();
    soon("a free folder", || platform::lock(&root).unwrap().is_some());
    fs::remove_dir_all(&root).unwrap();
}
#[test]
#[ignore = "started by the test above"]
fn holds_the_lock() {
    let Ok(root) = std::env::var("HELIOPAUSE_ROOT") else { return };
    let _lock = platform::lock(Path::new(&root)).unwrap().unwrap();
    fs::write(Path::new(&root).join("held"), "").unwrap();
    std::thread::sleep(Duration::from_secs(60));
}

fn child(name: &str, env: &[(&str, &str)]) -> std::process::Child {
    Command::new(std::env::current_exe().unwrap()).args(["--exact", name, "--ignored", "--nocapture"]).envs(env.iter().copied()).stdout(Stdio::null()).stderr(Stdio::null()).spawn().unwrap()
}

/// A launcher without a window: looks for a build, brings it, puts it in its place. Killed from outside at any moment.
#[test]
#[ignore = "started by the test below"]
fn one_launcher() {
    let (Ok(root), Ok(port)) = (std::env::var("HELIOPAUSE_ROOT"), std::env::var("HELIOPAUSE_PORT")) else { return };
    let net = launcher::net::Net::new(&format!("http://127.0.0.1:{port}")).unwrap();
    let store = store::Store::new(root.into(), vec![ed25519_dalek::SigningKey::from_bytes(&[7; 32]).verifying_key()], "test").unwrap();
    let _lock = platform::lock(&store.root).unwrap().unwrap();
    let download = Download::new(net.clone());
    loop {
        let done = net.feed().and_then(|envelope| {
            let Some(release) = store.offer(&open(&envelope, &store.keys)?, false)? else { return Ok(true) };
            let folder = store.builds().join(store::id(&release));
            let part = if folder.is_dir() { folder } else { folder.with_extension("part") };
            download.start(&release, &part)?;
            store.commit(&release, &envelope)?;
            Ok::<bool, Trouble>(false)
        });
        if done.unwrap_or(false) { return; }
    }
}

/// KILLS=1000 for more than the usual number.
#[test]
fn killed_at_any_moment_the_game_stays_whole() {
    let kills: u64 = std::env::var("KILLS").map_or(300, |k| k.parse().unwrap());
    let done = Mutex::new(BTreeMap::<String, u64>::new());
    std::thread::scope(|scope| for seat in 0..4u64 {
        let done = &done;
        scope.spawn(move || {
            let b = Bench::new(&format!("kill{seat}"));
            b.host.storm.store(5, Relaxed);
            b.host.chance.store(seat, Relaxed);
            let chance = AtomicU64::new(1000 + seat);
            let build = |n: u32| -> Files {
                let mut files = first();
                files[0].1[..4].copy_from_slice(&n.to_le_bytes());
                files[1].1.splice(1_000_000..1_000_000 + n as usize % 7 * 100, noise(n, 1_000_000));
                files.push(("Game_Data/more.bin", noise(n / 3, 2_000_000)));
                files
            };
            let mut builds: BTreeMap<u32, Files> = BTreeMap::new();
            let mut newest = 1;
            builds.insert(1, build(1));
            b.publish(1, &builds[&1]);
            // The first one may finish. How long that takes says when to kill the others.
            let begin = Instant::now();
            assert!(child("one_launcher", &[("HELIOPAUSE_ROOT", b.root.to_str().unwrap()), ("HELIOPAUSE_PORT", &b.port.to_string())]).wait().unwrap().success());
            let (mut played, mut time) = (1, begin.elapsed().as_millis() as u64 * 5 / 4);
            b.plays(1, &builds[&1]);
            let count = |what: &str| *done.lock().unwrap().entry(what.into()).or_default() += 1;
            for _ in 0..kills / 4 {
                let begin = Instant::now();
                let mut child = child("one_launcher", &[("HELIOPAUSE_ROOT", b.root.to_str().unwrap()), ("HELIOPAUSE_PORT", &b.port.to_string())]);
                let end = Duration::from_millis(dice(&chance) % time);
                while begin.elapsed() < end && child.try_wait().unwrap().is_none() { std::thread::sleep(Duration::from_millis(1)); }
                if child.try_wait().unwrap().is_none() { child.kill().unwrap(); count("killed"); } else { time = (time * 4 / 5).max(150); count("was done before"); }
                child.wait().unwrap();
                time += time / 40;

                // Whatever happened: the newest build that was ever finished can be played, byte for byte.
                let now = b.store.current().map_or(0, |c| c.release.build);
                assert!(now >= played, "build {played} was there and is gone");
                if now > 0 { b.plays(now, &builds[&now]); }
                if now > played { count("new build in its place"); }
                played = now;
                let names: Vec<String> = fs::read_dir(b.store.builds()).into_iter().flatten().flatten().map(|e| e.file_name().to_string_lossy().into_owned()).collect();
                if names.iter().any(|n| n.ends_with(".part")) { count("left half a build"); }
                if names.iter().any(|n| n.ends_with(".gone")) { count("while clearing away"); }
                if names.iter().any(|n| n.ends_with(".new")) || b.root.join("state.new").exists() { count("while writing the state"); }

                // The power went off as well: something in the unfinished build never reached the disk.
                if dice(&chance) % 4 == 0 {
                    for part in names.iter().filter(|n| n.ends_with(".part")) {
                        let file = b.store.builds().join(part).join("Game_Data/big.assets");
                        if let Ok(mut data) = fs::read(&file) {
                            let (at, long) = (dice(&chance) as usize % data.len().max(1), dice(&chance) as usize % 500_000);
                            if dice(&chance) % 2 == 0 { data.truncate(at); } else { data.iter_mut().skip(at).take(long).for_each(|x| *x = 0); }
                            fs::write(&file, data).unwrap();
                            count("damaged half a build");
                        }
                    }
                }
                // Now and then a newer build comes, also while the last one is only half here.
                if played == newest || dice(&chance) % 12 == 0 { newest += 1; builds.insert(newest, build(newest)); b.publish(newest, &builds[&newest]); }
            }
            assert!(child("one_launcher", &[("HELIOPAUSE_ROOT", b.root.to_str().unwrap()), ("HELIOPAUSE_PORT", &b.port.to_string())]).wait().unwrap().success());
            b.plays(newest, &builds[&newest]);
            assert_eq!(fs::read_dir(b.store.builds()).unwrap().count() % 3, 0, "nothing is left lying about");
        });
    });
    let done = done.into_inner().unwrap();
    println!("{done:?}");
    assert!(done["killed"] > kills / 2 && done["new build in its place"] > kills / 20, "{done:?}");
}

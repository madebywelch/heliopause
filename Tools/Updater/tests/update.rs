//! Install, update, break off, go on, go back and repair, with small builds from a feed on this machine.
//! The same file runs on Mac and, built for Windows, on Windows or Wine.
mod bench;
use bench::*;
use base64::{engine::general_purpose::STANDARD as BASE64, Engine};
use launcher::{download::{Download, State, Why}, feed::*, trouble::Kind};
use std::{fs, sync::{atomic::Ordering::Relaxed, Arc}, time::Duration};

#[test]
fn installs_and_loads_only_what_changed() {
    let b = Bench::new("changed");
    b.publish(72, &first());
    assert!(b.go().unwrap());
    b.plays(72, &first());
    assert!(b.sent() > 5_200_000);
    assert!(!b.go().unwrap(), "nothing new");
    b.sent();
    b.publish(73, &second());
    assert!(b.go().unwrap());
    b.plays(73, &second());
    let sent = b.sent();
    assert!(sent < 420_000, "{sent} bytes for 400,000 new ones");
    assert_eq!(b.store.previous().unwrap().release.build, 72);
}

#[test]
fn goes_on_after_a_break() {
    let b = Bench::new("break");
    b.publish(72, &first());
    b.go().unwrap();
    let mut files = first();
    files[1].1 = noise(9, 8_000_000);
    b.publish(73, &files);
    b.sent();
    b.host.cut.store(3_000_000, Relaxed);
    // The line goes dead in the middle. The launcher keeps trying until it is closed.
    let download = Arc::new(Download::new(b.net.clone()));
    let closer = download.clone();
    std::thread::spawn(move || { while closer.progress().trouble.is_none() { std::thread::sleep(Duration::from_millis(20)); } closer.cancel(); });
    assert_eq!(b.update(&download).unwrap_err().kind, Kind::Stopped);
    assert_eq!(download.progress().state, State::Cancelled);
    b.plays(72, &first());
    b.host.cut.store(0, Relaxed);
    let before = b.sent();
    assert!(before >= 3_000_000);
    b.go().unwrap();
    b.plays(73, &files);
    let after = b.sent();
    assert!(after < 5_700_000, "{after} bytes after {before}");
}

#[test]
fn a_pause_holds_until_nobody_asks_for_it() {
    let b = Bench::new("pause");
    b.publish(72, &first());
    let download = Arc::new(Download::new(b.net.clone()));
    download.pause(Why::Asked);
    download.pause(Why::Playing);
    let watcher = download.clone();
    let host = b.host.clone();
    let hand = std::thread::spawn(move || {
        while watcher.progress().state != State::Paused { std::thread::sleep(Duration::from_millis(10)); }
        watcher.resume(Why::Asked);
        std::thread::sleep(Duration::from_millis(600));
        assert_eq!(watcher.progress().state, State::Paused, "the game still runs");
        assert!(host.sent.load(Relaxed) < 100_000, "nothing is loaded meanwhile");
        watcher.resume(Why::Playing);
    });
    assert!(b.update(&download).unwrap());
    hand.join().unwrap();
    assert_eq!(download.progress().state, State::Done);
    b.plays(72, &first());
}

#[test]
fn line_that_comes_back_needs_no_click() {
    let b = Bench::new("back");
    b.publish(72, &first());
    b.host.cut.store(1_000_000, Relaxed);
    let host = b.host.clone();
    std::thread::spawn(move || { std::thread::sleep(Duration::from_millis(2500)); host.cut.store(0, Relaxed); });
    assert!(b.go().unwrap());
    b.plays(72, &first());
}

#[test]
fn a_host_without_ranges_works_too() {
    let b = Bench::new("plain");
    b.host.plain.store(true, Relaxed);
    b.publish(72, &first());
    b.go().unwrap();
    b.publish(73, &second());
    b.go().unwrap();
    b.plays(73, &second());
}

#[test]
fn damaged_download_is_not_used() {
    let b = Bench::new("spoiled");
    b.publish(72, &first());
    b.go().unwrap();
    b.publish(73, &second());
    b.host.files.lock().unwrap().get_mut("pack-73.bin").unwrap()[150_000] ^= 1;
    assert_eq!(b.go().unwrap_err().kind, Kind::Spoiled);
    b.plays(72, &first());
    b.host.files.lock().unwrap().get_mut("pack-73.bin").unwrap()[150_000] ^= 1;
    b.go().unwrap();
    b.plays(73, &second());
}

#[test]
fn only_our_signature_counts() {
    let b = Bench::new("signature");
    let (old, _) = b.publish(72, &first());
    b.publish(73, &second());
    b.go().unwrap();
    // Somebody plays back an older feed that was signed once.
    b.host.files.lock().unwrap().insert(FEED.into(), serde_json::to_vec(&old).unwrap());
    assert!(!b.go().unwrap());
    let payload = String::from_utf8(BASE64.decode(&old.payload).unwrap()).unwrap().replace("\"build\":72", "\"build\":99");
    let forged = Envelope { payload: BASE64.encode(payload), signature: old.signature.clone() };
    b.host.files.lock().unwrap().insert(FEED.into(), serde_json::to_vec(&forged).unwrap());
    assert_eq!(b.go().unwrap_err().kind, Kind::Unsigned);
    b.host.files.lock().unwrap().insert(FEED.into(), b"<html>Please log in to the hotel".to_vec());
    assert_eq!(b.go().unwrap_err().kind, Kind::Login);
    b.host.status.store(503, Relaxed);
    assert_eq!(b.go().unwrap_err().kind, Kind::NoAnswer);
    b.plays(73, &second());
}

#[test]
fn a_list_cannot_write_elsewhere() {
    let b = Bench::new("outside");
    b.publish(72, &first());
    let packed = b.host.files.lock().unwrap()["list-72.zst"].clone();
    let good: List = serde_json::from_slice(&unpack(&packed, LIST_LIMIT).unwrap()).unwrap();
    for path in ["../evil", "/evil", "a/../../evil", "C:\\evil", "GAME.EXE", "Game.exe/evil"] {
        let mut list = good.clone();
        list.files.push(Item { path: path.into(), program: false, link: None, pieces: vec![0] });
        b.sign(73, &list, "Game.exe");
        assert_eq!(b.go().unwrap_err().kind, Kind::Spoiled, "{path}");
    }
    assert!(b.store.current().is_none());
}

#[test]
fn back_stays_back_until_something_newer() {
    let b = Bench::new("goback");
    b.publish(72, &first());
    b.go().unwrap();
    b.publish(73, &second());
    b.go().unwrap();
    b.store.go_back().unwrap();
    b.plays(72, &first());
    assert!(!b.go().unwrap(), "73 does not return by itself");
    b.store.go_back().unwrap();
    b.plays(73, &second());
    b.store.go_back().unwrap();
    let mut third = second();
    third[2].1 = b"third".to_vec();
    b.publish(74, &third);
    assert!(b.go().unwrap());
    b.plays(74, &third);
    assert_eq!(b.store.previous().unwrap().release.build, 72);
    assert_eq!(fs::read_dir(b.store.builds()).unwrap().count(), 6, "two builds, each with its paper");
}

#[test]
fn damage_is_seen_and_repaired() {
    let b = Bench::new("repair");
    b.publish(72, &first());
    b.go().unwrap();
    let now = b.store.current().unwrap();
    let mend = || {
        assert_eq!(b.store.ready(&now).unwrap_err().kind, Kind::Damaged);
        b.sent();
        Download::new(b.net.clone()).verify(&now.release, &now.folder).unwrap();
        b.plays(72, &first());
        assert!(b.sent() < 260_000);
    };
    fs::remove_file(now.folder.join("Game.exe")).unwrap();
    mend();
    let mut program = first()[0].1.clone();
    program[200_000] ^= 1;
    fs::write(now.folder.join("Game.exe"), program).unwrap();
    mend();
    fs::write(now.folder.join("Game_Data/a/small.txt"), "hello longer").unwrap();
    mend();
}

#[test]
fn a_crash_between_the_last_steps_heals() {
    let b = Bench::new("crash");
    b.publish(72, &first());
    b.go().unwrap();
    let before = fs::read(b.root.join("state.json")).unwrap();
    b.publish(73, &second());
    b.go().unwrap();
    // The folder is in its place, the state is still the old one.
    fs::write(b.root.join("state.json"), before).unwrap();
    b.plays(72, &first());
    b.sent();
    b.go().unwrap();
    b.plays(73, &second());
    assert!(b.sent() < 5_000, "everything was here");
    // A state that cannot be read is like a first install, with everything already here.
    fs::write(b.root.join("state.json"), "{").unwrap();
    assert!(b.store.current().is_none());
    b.go().unwrap();
    b.plays(73, &second());
    assert!(b.sent() < 5_000);
}

#[test]
fn a_newer_build_uses_what_a_broken_off_one_left() {
    let b = Bench::new("left");
    b.publish(72, &first());
    b.host.cut.store(3_000_000, Relaxed);
    let download = Arc::new(Download::new(b.net.clone()));
    let closer = download.clone();
    std::thread::spawn(move || { while closer.progress().trouble.is_none() { std::thread::sleep(Duration::from_millis(20)); } closer.cancel(); });
    assert_eq!(b.update(&download).unwrap_err().kind, Kind::Stopped);
    assert_eq!(download.progress().state, State::Cancelled);
    b.host.cut.store(0, Relaxed);
    b.sent();
    b.publish(73, &second());
    b.go().unwrap();
    b.plays(73, &second());
    assert!(b.sent() < 3_600_000);
}

#[test]
fn an_old_feed_brings_nothing() {
    let b = Bench::new("replay");
    let (old, _) = b.publish(72, &first());
    let (new, _) = b.publish(73, &second());
    b.go().unwrap();
    // The owner published something else on top of an old feed: its number is new, its game is not.
    b.change(&old, |feed| feed.serial = 9999);
    assert!(!b.go().unwrap());
    b.plays(73, &second());
    // A new computer has seen nothing yet, but its launcher knows when it was made.
    let mut fresh = launcher::store::Store::new(b.root.join("fresh"), b.store.keys.clone(), "test").unwrap();
    let (old, new) = (open(&old, &b.store.keys).unwrap(), open(&new, &b.store.keys).unwrap());
    fresh.since = new.serial;
    assert!(fresh.stale(&old).unwrap() && fresh.offer(&old, false).unwrap().is_none());
    assert!(!fresh.stale(&new).unwrap() && fresh.offer(&new, false).unwrap().is_some());
}

#[cfg(unix)]
#[test]
fn what_cannot_be_read_is_not_empty() {
    use std::os::unix::fs::PermissionsExt;
    let b = Bench::new("unread");
    b.publish(72, &first());
    b.go().unwrap();
    let state = b.root.join("state.json");
    let before = fs::read(&state).unwrap();
    fs::set_permissions(&state, fs::Permissions::from_mode(0o000)).unwrap();
    b.publish(73, &second());
    assert_eq!(b.go().unwrap_err().kind, Kind::NoWrite);
    fs::set_permissions(&state, fs::Permissions::from_mode(0o644)).unwrap();
    assert!(fs::read(&state).unwrap() == before);
    // A lock nobody can have is told from one that somebody has.
    let root = b.root.join("closed");
    fs::create_dir_all(&root).unwrap();
    fs::set_permissions(&root, fs::Permissions::from_mode(0o555)).unwrap();
    assert_eq!(launcher::platform::lock(&root).err().unwrap().kind, Kind::NoWrite);
}

#[test]
fn a_spare_key_and_a_second_address_take_over() {
    let b = Bench::new("spare");
    let (envelope, _) = b.publish(72, &first());
    let text = |seed: u8| BASE64.encode(ed25519_dalek::SigningKey::from_bytes(&[seed; 32]).verifying_key().to_bytes());
    assert!(open(&envelope, &open_keys(&format!("{}\n{}\n", text(9), text(7))).unwrap()).is_ok());
    assert_eq!(open(&envelope, &open_keys(&text(9)).unwrap()).unwrap_err().kind, Kind::Unsigned);
    assert!(open_keys("").is_err() && open_keys(&format!("{} nonsense", text(7))).is_err());
    // The name of the first address does not exist any more. The second one holds nothing but a copy of the feed, which names the new place.
    let (copy, port) = Host::default().open();
    let moved = b.change(&envelope, |feed| feed.place = Some(format!("http://127.0.0.1:{}", b.port)));
    copy.files.lock().unwrap().insert(FEED.into(), serde_json::to_vec(&moved).unwrap());
    let net = launcher::net::Net::new(&format!("https://heliopause.invalid http://127.0.0.1:{port}")).unwrap();
    let engine = launcher::engine::Engine::start(b.store.clone(), net, false, || {});
    wait_for("the game on offer", || engine.look().offered.is_some());
    engine.act(launcher::view::Action::Install);
    wait_for("the game", || b.store.current().is_some() && engine.look().phase == launcher::view::Phase::Idle);
    b.plays(72, &first());
    engine.close();
}
fn wait_for(what: &str, yes: impl Fn() -> bool) { let end = std::time::Instant::now() + Duration::from_secs(80); while !yes() { assert!(std::time::Instant::now() < end, "waited for: {what}"); std::thread::sleep(Duration::from_millis(50)); } }

#[test]
fn a_launcher_that_does_not_come_holds_up_no_game() {
    let b = Bench::new("holdup");
    let (envelope, game) = b.publish(72, &first());
    b.change(&envelope, |feed| { feed.launchers.insert(SYSTEM.into(), Release { build: 9, list: "list-launcher.zst".into(), ..game.clone() }); feed.games.insert(SYSTEM.into(), game); });
    *b.host.busy.lock().unwrap() = "list-launcher.zst".into();
    let store = launcher::store::Store::new(b.root.join("seat"), b.store.keys.clone(), SYSTEM).unwrap();
    let engine = launcher::engine::Engine::start(store, b.net.clone(), false, || {});
    wait_for("the game on offer", || engine.look().offered.is_some());
    assert!(engine.heard() && !engine.whole(), "the next launcher is still missing");
    engine.close();
}

#[cfg(windows)]
#[test]
fn a_held_file_is_waited_for() {
    use std::os::windows::fs::OpenOptionsExt;
    let b = Bench::new("held");
    b.publish(72, &first());
    b.go().unwrap();
    let state = b.root.join("state.json");
    let held = fs::OpenOptions::new().read(true).share_mode(1).open(&state).unwrap();
    std::thread::spawn(move || { std::thread::sleep(Duration::from_secs(2)); drop(held); });
    b.publish(73, &second());
    b.go().unwrap();
    b.plays(73, &second());
    let _held = fs::OpenOptions::new().read(true).share_mode(1).open(&state).unwrap();
    b.publish(74, &first());
    assert_eq!(b.go().unwrap_err().kind, Kind::Held);
    b.plays(73, &second());
}

#[test]
fn a_required_launcher_must_be_available_for_this_system() {
    use launcher::{engine::Engine, view::{Action, Phase}, trouble::Help};
    let b = Bench::new("required");
    let (envelope, _) = b.publish(72, &first());
    b.change(&envelope, |feed| feed.needs = launcher::LAUNCHER + 1);
    let engine = Engine::start(b.store.clone(), b.net.clone(), false, || {});
    wait_for("a retry or a game", || engine.look().trouble.is_some() || engine.look().offered.is_some());
    let deck = engine.look();
    assert!(deck.offered.is_none() && !engine.wants_restart() && !engine.whole(), "no compatible launcher");
    assert_eq!(deck.trouble.unwrap().kind, Kind::NoAnswer);
    // The publisher corrects the feed. No stale release was installed in the meantime.
    b.publish(73, &second());
    engine.act(Action::Help(Help::TryAgain));
    wait_for("a usable offer", || engine.look().offered.is_some_and(|(build, _)| build == 73) && engine.look().phase == Phase::Idle);
    assert!(b.store.current().is_none());
    engine.close();
}

#[test]
fn a_rejected_launcher_does_not_delay_the_game() {
    let b = Bench::new("rejected");
    let (envelope, game) = b.publish(72, &first());
    let new = Release { build: 9, list: "launcher.zst".into(), ..game };
    let id = launcher::store::id(&new);
    b.change(&envelope, |feed| { feed.launchers.insert("test".into(), new); });
    fs::create_dir_all(b.root.join("launcher")).unwrap();
    for _ in 0..3 { launcher::starter::dud(&b.root, &id); }
    let engine = launcher::engine::Engine::start(b.store.clone(), b.net.clone(), false, || {});
    let start = std::time::Instant::now();
    wait_for("the game on offer", || engine.look().offered.is_some() || start.elapsed() > Duration::from_secs(5));
    assert!(engine.look().offered.is_some() && engine.whole(), "a failed trial must not block a compatible game");
    engine.close();
}

#[test]
fn a_temporary_file_lock_does_not_disqualify_a_working_launcher() {
    use launcher::{platform, starter::{self, Choice}};
    let b = Bench::new("brief-lock");
    let (_, next) = b.publish(2, &[("Launcher.exe", b"two".to_vec())]);
    let part = b.root.join("launcher/next.part");
    fs::create_dir_all(&part).unwrap();
    fs::write(part.join(&next.run), b"two").unwrap();
    starter::arm(&b.root, &next, &part).unwrap();
    let open = || match starter::choose(&b.root, 1, platform::lock(&b.root).unwrap()) {
        Choice::Open(_, lock) => lock,
        _ => panic!("a temporary file lock counted as a failed launch"),
    };
    let lock = open();
    starter::shown(&b.root, false);
    assert!(starter::proved(&b.root) && starter::calm(&b.root, false));
    drop(lock);
    for _ in 0..4 {
        let _lock = open();
        starter::failed(&b.root, true);
    }
    let _lock = open();
}

#[test]
fn first_run_failure_offers_the_previous_build() {
    use launcher::{trouble::Help, view::{Action, Deck, View}};
    let b = Bench::new("trial");
    b.publish(72, &[("Game.exe", vec![72])]);
    b.go().unwrap();
    let old = b.store.current().unwrap();
    assert!(b.store.ended(&old, Duration::from_secs(180), false).is_some());
    b.publish(73, &[("Game.exe", vec![73])]);
    b.go().unwrap();
    assert!(b.store.ended(&old, Duration::from_secs(60), false).is_none());
    let build = b.store.current().unwrap();
    let view = |seconds, success| View::of(&Deck {
        installed: Some(build.release.build),
        previous: b.store.previous().map(|p| p.release.build),
        trouble: b.store.ended(&build, Duration::from_secs(seconds), success),
        ..Deck::default()
    });
    for failed in [view(60, false), view(3, true)] {
        assert_eq!(failed.main, Some(("Play build 0072".into(), Action::PlayPrevious(72))));
        assert_eq!(failed.second, Some(("Make a report".into(), Action::Help(Help::Report))));
        assert!(failed.links.iter().any(|(_, action)| *action == Action::Play));
        assert_eq!(b.store.current().unwrap().id, build.id);
    }
    assert!(!view(60, true).worry);
    assert!(b.store.ended(&b.store.current().unwrap(), Duration::from_secs(60), false).is_none());
    assert_eq!(view(3, false).main.unwrap().1, Action::Play);
}

#[test]
fn three_short_errors_suggest_the_driver() {
    use launcher::view::{Action, Deck, Phase, View};
    let b = Bench::new("driver");
    b.publish(72, &[("Game.exe", vec![72])]);
    b.go().unwrap();
    let old = b.store.current().unwrap();
    b.publish(73, &[("Game.exe", vec![73])]);
    b.go().unwrap();
    let build = b.store.current().unwrap();
    let crash = Some(3221225477u32 as i32);
    let ended = |seconds, code| b.store.windows_ended(&build, Duration::from_secs(seconds), code, || "Intel Iris Xe".into());
    let warning = |seconds, code| ended(seconds, code).is_some_and(|t| t.kind == Kind::Graphics(73));
    b.store.windows_ended(&old, Duration::from_secs(40), crash, || unreachable!());
    assert!(!warning(59, Some(1)));
    assert!(!warning(32, crash));
    let deck = Deck { installed: Some(73), previous: Some(72), trouble: ended(44, crash), ..Deck::default() };
    let report = ("Report a problem".into(), Action::Report);
    let view = View::of(&deck);
    assert_eq!(view.heading, "The game closed three times");
    assert!(view.line.contains("Intel Iris Xe") && view.line.contains("driver"));
    assert_eq!(view.main, Some(("Play".into(), Action::Play)));
    assert_eq!(view.second, Some(report.clone()));
    assert_eq!(view.links, vec![("Back to build 0072".into(), Action::GoBack)]);
    assert_eq!(b.store.current().unwrap().id, build.id);

    for unavailable in [Deck { previous: None, ..deck.clone() }, Deck { running: true, ..deck.clone() }] {
        let view = View::of(&unavailable);
        assert_eq!(view.second, Some(report.clone()));
        assert!(view.links.is_empty());
    }
    let loading = Phase::Loading { done: 1, total: 9, speed: 0, left: None };
    let view = View::of(&Deck { phase: loading, ..deck });
    assert_eq!(view.main.unwrap().1, Action::Play);
    assert!(view.small.is_some() && view.second.is_none());
    assert_eq!(view.links, vec![("Pause".into(), Action::Pause), report]);
    assert!(warning(119, crash));
    for reset in [(120, crash), (40, Some(0)), (30, None)] {
        assert!(!warning(reset.0, reset.1));
        assert!(!warning(40, crash));
        assert!(!warning(40, crash));
        assert!(warning(40, crash));
    }
}

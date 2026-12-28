//! Real builds, only by hand: how large is an update, and how long does it take?
//!   BUILDS="a/Heliopause.app b/Heliopause.app" cargo test --release --features publish,sample --test real -- --ignored --nocapture
//! SYSTEM=windows for folders of Windows builds, SPEED in bytes a second, FAR in milliseconds, JUMP=1 also goes from the first straight to the last.
mod bench;
use bench::*;
use launcher::{download::{Download, State}, feed::*, net::Net, store::{self, Store}};
use std::{fs, io::Write, path::Path, process::{Command, Stdio}, sync::{atomic::Ordering::Relaxed, Arc}, time::{Duration, Instant}};

fn publish(words: &[&str], input: &str) -> String {
    let mut child = Command::new(env!("CARGO_BIN_EXE_publish")).args(words).stdin(Stdio::piped()).stdout(Stdio::piped()).stderr(Stdio::piped()).spawn().unwrap();
    child.stdin.take().unwrap().write_all(input.as_bytes()).unwrap();
    let out = child.wait_with_output().unwrap();
    assert!(out.status.success(), "{}", String::from_utf8_lossy(&out.stderr));
    String::from_utf8(out.stdout).unwrap()
}

#[test]
#[ignore = "needs real builds"]
fn real_builds() {
    let env = |name: &str| std::env::var(name).ok();
    let number = |name: &str| env(name).map_or(0, |v| v.parse::<u64>().unwrap());
    let system = env("SYSTEM").unwrap_or("mac".into());
    let builds: Vec<String> = env("BUILDS").unwrap().split_whitespace().map(Into::into).collect();
    let root = std::env::temp_dir().join(format!("heliopause-real-{}", std::process::id()));
    let feed_folder = root.join("feed");
    fs::create_dir_all(&feed_folder).unwrap();
    let changes = root.join("changes");
    fs::write(&changes, (1..200).rev().map(|n| format!("{n:04}\n- A line\n- Another line\n- A third line\n\n")).collect::<String>()).unwrap();
    let keys = publish(&["new-key"], "");
    let (seed, public) = keys.trim().split_once('\n').unwrap();
    let key = open_keys(public).unwrap();
    let (host, port) = Host { folder: Some(feed_folder.clone()), speed: number("SPEED").into(), far: number("FAR").into(), ..Host::default() }.open();
    let net = Net::new(&format!("http://127.0.0.1:{port}")).unwrap();
    let tester = Store::new(root.join("tester"), key.clone(), &system).unwrap();
    let late = Store::new(root.join("late"), key, &system).unwrap();
    let update = |store: &Store| {
        host.sent.store(0, Relaxed); host.asked.store(0, Relaxed); host.lines.store(0, Relaxed);
        let begin = Instant::now();
        let envelope = net.feed().unwrap();
        let release = store.offer(&open(&envelope, &store.keys).unwrap(), false).unwrap().expect("a new build");
        let folder = store.builds().join(format!("{}.part", store::id(&release)));
        let download = Arc::new(Download::new(net.clone()));
        let (mut looked, watched) = (0.0, download.clone());
        let worker = std::thread::spawn({ let (release, folder) = (release.clone(), folder.clone()); move || watched.start(&release, &folder) });
        while !worker.is_finished() {
            let now = download.progress();
            assert!(now.done <= now.total.max(1));
            if now.state == State::Looking || looked == 0.0 { looked = begin.elapsed().as_secs_f64(); }
            std::thread::sleep(Duration::from_millis(5));
        }
        worker.join().unwrap().unwrap();
        store.commit(&release, &envelope).unwrap();
        let list = fs::metadata(folder.with_extension("list")).unwrap().len();
        println!("   {:04}: {:.2} MB loaded, {:.2} of it the list, {} questions, {} lines, {:.1} s, the first {:.1} on the disk", release.build, host.sent.load(Relaxed) as f64 / 1e6, list as f64 / 1e6,
            host.asked.load(Relaxed), host.lines.load(Relaxed), begin.elapsed().as_secs_f64(), looked);
    };
    for (i, build) in builds.iter().enumerate() {
        let option = format!("--{system}");
        let words = vec!["feed", "--out", feed_folder.to_str().unwrap(), "--changes", changes.to_str().unwrap(), &option, build];
        println!("{}", publish(&words, seed).trim());
        update(&tester);
        if i == 0 && env("JUMP").is_some() { update(&late); }
    }
    if env("JUMP").is_some() { println!("From the first straight to the last"); update(&late); }
    same(Path::new(builds.last().unwrap()), &tester, &system);
    let begin = Instant::now();
    let now = tester.current().unwrap();
    Download::new(net.clone()).verify(&now.release, &now.folder).unwrap();
    println!("Reading everything again for a repair: {:.1} s", begin.elapsed().as_secs_f64());
    fs::remove_dir_all(&root).unwrap();
}

/// The build of the tester against the one that was published, by a program that knows nothing of this.
fn same(build: &Path, tester: &Store, system: &str) {
    let folder = tester.current().unwrap().folder;
    let folder = if system == "mac" { folder.join(build.file_name().unwrap()) } else { folder };
    let out = Command::new("/usr/bin/diff").arg("-r").args(["-x", "*DoNotShip*", "-x", "*DontShip*", "-x", "*.pdb", "-x", ".DS_Store"]).arg(build).arg(&folder).output().unwrap();
    assert!(out.status.success(), "{}", String::from_utf8_lossy(&out.stdout));
    if system == "mac" { assert!(Command::new("/usr/bin/codesign").args(["--verify", "--deep", "--strict"]).arg(&folder).status().unwrap().success(), "the seal of the app"); }
    println!("The build on the disk is the one that was published");
}

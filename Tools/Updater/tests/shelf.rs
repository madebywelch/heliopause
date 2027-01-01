//! Publishing into a bucket. The bucket is a small stand-in that speaks as much S3 as is needed and has bad moments.
mod bench;
use base64::{engine::general_purpose::STANDARD as BASE64, Engine};
use bench::*;
use launcher::{download::Download, feed::*, net::Net, store::{self, Store}};
use sha2::{Digest, Sha256};
use std::{collections::{BTreeMap, HashMap}, fs, io::{Read, Write}, net::{TcpListener, TcpStream}, path::{Path, PathBuf}, process::{Child, Command, Output, Stdio},
    sync::{atomic::{AtomicU64, Ordering::Relaxed}, mpsc, Arc, Mutex}, time::Duration};

#[derive(Default)]
struct Pail {
    feed_reads: Mutex<Option<mpsc::Sender<mpsc::Sender<()>>>>,
    things: Mutex<BTreeMap<String, (Vec<u8>, bool)>>, puts: Mutex<Vec<String>>, asked: AtomicU64, bad: AtomicU64, slow: AtomicU64,
}

impl Pail {
    fn open() -> (Arc<Pail>, String) {
        let pail = Arc::new(Pail::default());
        let listener = TcpListener::bind("127.0.0.1:0").unwrap();
        let address = format!("http://{}/game", listener.local_addr().unwrap());
        let served = pail.clone();
        std::thread::spawn(move || for stream in listener.incoming().flatten() {
            let pail = served.clone();
            std::thread::spawn(move || { let mut stream = stream; while pail.answer(&mut stream).is_some() {} });
        });
        (pail, address)
    }
    fn answer(&self, stream: &mut TcpStream) -> Option<()> {
        let mut head = Vec::new();
        let mut byte = [0];
        while !head.ends_with(b"\r\n\r\n") { if stream.read(&mut byte).unwrap_or(0) == 0 { return None; } head.push(byte[0]); }
        let head = String::from_utf8(head).unwrap();
        let mut lines = head.lines();
        let first: Vec<&str> = lines.next().unwrap().split_whitespace().collect();
        let heads: HashMap<String, &str> = lines.filter_map(|l| l.split_once(": ")).map(|(a, b)| (a.to_lowercase(), b)).collect();
        let mut body = vec![0; heads.get("content-length").map_or(0, |n| n.parse().unwrap())];
        stream.read_exact(&mut body).ok()?;
        std::thread::sleep(Duration::from_millis(self.slow.load(Relaxed)));
        let count = self.asked.fetch_add(1, Relaxed);
        let (path, query) = first[1].split_once('?').unwrap_or((first[1], ""));
        let name = path.strip_prefix("/game").unwrap().trim_start_matches('/').to_string();
        let mark = |data: &[u8]| format!("\"{}\"", &hash(data)[..32]);
        let proof = heads["authorization"];
        assert!(proof.starts_with("AWS4-HMAC-SHA256 Credential=the-id/") && proof.contains("/auto/s3/aws4_request") && !head.contains("the-secret"));
        let sum: String = Sha256::digest(&body).iter().map(|b| format!("{b:02x}")).collect();
        assert_eq!(heads["x-amz-content-sha256"], sum);
        let bad = self.bad.load(Relaxed);
        let mut things = self.things.lock().unwrap();
        let (status, text, more) = match first[0] {
            _ if bad > 0 && count % bad == 1 => (500, b"<Error><Code>InternalError</Code></Error>".to_vec(), String::new()),
            "GET" if name.is_empty() => {
                assert!(query.ends_with("list-type=2"));
                let from: usize = query.strip_prefix("continuation-token=").map_or(0, |t| t.split('%').next().unwrap().parse().unwrap());
                let mut text = String::from("<ListBucketResult>");
                for (name, (data, old)) in things.iter().skip(from).take(7) {
                    text += &format!("<Contents><Key>{name}</Key><LastModified>{}</LastModified><Size>{}</Size><ETag>&quot;x&quot;</ETag></Contents>", if *old { "2026-01-01T00:00:00.000Z" } else { "2099-01-01T00:00:00.000Z" }, data.len());
                }
                let more = from + 7 < things.len();
                text += &format!("<IsTruncated>{more}</IsTruncated>");
                if more { text += &format!("<NextContinuationToken>{}=/</NextContinuationToken>", from + 7); }
                (200, text.into_bytes(), String::new())
            }
            "GET" => match things.get(&name) { Some((data, _)) => (200, data.clone(), format!("ETag: {}\r\n", mark(data))), None => (404, vec![], String::new()) },
            "PUT" => {
                let here = things.get(&name).map(|t| mark(&t.0));
                let fits = heads.get("if-match").is_none_or(|m| here.as_deref() == Some(*m)) && (!heads.contains_key("if-none-match") || here.is_none());
                assert_eq!(heads["cache-control"].contains("immutable"), name.starts_with("pack-") || name.starts_with("list-"));
                if fits { self.puts.lock().unwrap().push(name.clone()); things.insert(name, (body, false)); }
                (if fits { 200 } else { 412 }, vec![], String::new())
            }
            "DELETE" => { things.remove(&name); (204, vec![], String::new()) }
            other => panic!("{other}"),
        };
        drop(things);
        // Hold only successful snapshots, outside the bucket lock. A 412 also leads to a GET.
        if first[0] == "GET" && path == "/game/feed.json" && status == 200 {
            let gate = self.feed_reads.lock().unwrap().clone();
            if let Some(gate) = gate {
                let (release, wait) = mpsc::channel();
                gate.send(release).ok()?;
                wait.recv().ok()?;
            }
        }
        write!(stream, "HTTP/1.1 {status} X\r\nContent-Length: {}\r\n{more}\r\n", text.len()).ok()?;
        stream.write_all(&text).ok()
    }
    fn names(&self) -> Vec<String> { self.things.lock().unwrap().keys().cloned().collect() }
}

struct Desk { root: PathBuf, address: String }
impl Desk {
    fn folder(&self, build: u32, big: &[u8]) -> PathBuf {
        let folder = self.root.join(format!("build{build}"));
        fs::create_dir_all(folder.join("Game_Data/Managed")).unwrap();
        fs::write(folder.join("Game.exe"), noise(1, 300_000)).unwrap();
        let said: Vec<u8> = format!("Build {build:04}").encode_utf16().flat_map(u16::to_le_bytes).collect();
        fs::write(folder.join("Game_Data/Managed/Assembly-CSharp.dll"), [noise(2, 90_000), said].concat()).unwrap();
        fs::write(folder.join("Game_Data/big.assets"), big).unwrap();
        let changes = self.root.join(format!("changes{build}"));
        fs::write(&changes, format!("{build:04}\n- One\n- Two\n- Three\n")).unwrap();
        folder
    }
    fn start(&self, build: u32, big: &[u8]) -> Child {
        let (folder, changes) = (self.folder(build, big), self.root.join(format!("changes{build}")));
        let mut child = Command::new(env!("CARGO_BIN_EXE_publish")).args(["feed", "--store", &self.address, "--windows"]).arg(&folder).arg("--changes").arg(&changes)
            .stdin(Stdio::piped()).stdout(Stdio::piped()).stderr(Stdio::piped()).spawn().unwrap();
        write!(child.stdin.take().unwrap(), "{}\nthe-id\nthe-secret\n", BASE64.encode([7; 32])).unwrap();
        child
    }
    fn publish(&self, build: u32, big: &[u8]) -> Output { self.start(build, big).wait_with_output().unwrap() }
}
fn fine(out: Output) -> String { assert!(out.status.success(), "{}", String::from_utf8_lossy(&out.stderr)); String::from_utf8(out.stdout).unwrap() }

/// What a tester gets who comes now.
fn install(pail: &Pail, root: &Path) -> (u32, Vec<u8>) {
    let (host, port) = Host::default().open();
    *host.files.lock().unwrap() = pail.things.lock().unwrap().iter().map(|(n, t)| (n.clone(), t.0.clone())).collect();
    let net = Net::new(&format!("http://127.0.0.1:{port}")).unwrap();
    let _ = fs::remove_dir_all(root);
    let store = Store::new(root.into(), vec![ed25519_dalek::SigningKey::from_bytes(&[7; 32]).verifying_key()], "windows").unwrap();
    let envelope = net.feed().unwrap();
    let release = store.offer(&open(&envelope, &store.keys).unwrap(), false).unwrap().unwrap();
    Download::new(net).start(&release, &store.builds().join(format!("{}.part", store::id(&release)))).unwrap();
    let build = store.commit(&release, &envelope).unwrap();
    store.ready(&build).unwrap();
    (build.release.build, fs::read(build.folder.join("Game_Data/big.assets")).unwrap())
}

#[test]
fn a_bucket_is_filled_and_cleared() {
    let (pail, address) = Pail::open();
    let desk = Desk { root: std::env::temp_dir().join(format!("heliopause-shelf-{}", std::process::id())), address };
    let tester = desk.root.join("tester");
    fs::create_dir_all(&desk.root).unwrap();
    pail.bad.store(5, Relaxed);
    let mut big = noise(3, 30_000_000);
    fine(desk.publish(73, &big));
    assert!(pail.names().iter().filter(|n| n.starts_with("pack-")).count() >= 4);
    assert!(install(&pail, &tester) == (73, big.clone()));

    // Only what is new is sent, and the feed is the last thing a tester could see.
    big.splice(9_000_000..9_000_000, noise(4, 100_000));
    pail.puts.lock().unwrap().clear();
    println!("{}", fine(desk.publish(74, &big)));
    let puts = pail.puts.lock().unwrap().clone();
    assert!(puts.len() == 4 && puts[0].starts_with("pack-") && puts[1].starts_with("list-") && puts[2..] == ["feed.json", "past.json"], "{puts:?}");
    assert!(pail.things.lock().unwrap()[&puts[0]].0.len() < 500_000);
    assert!(install(&pail, &tester) == (74, big.clone()));

    // The Mac that publishes dies at any moment: testers see the build before, or the new one, whole.
    pail.slow.store(15, Relaxed);
    let (whole, mut broken) = (pail.names().len(), 0);
    let mut next = big.clone();
    next.splice(1_000_000..1_000_000, noise(10, 30_000_000));
    for wait in (1..).map(|i| i * 300) {
        let mut child = desk.start(75, &next);
        std::thread::sleep(Duration::from_millis(wait));
        let _ = child.kill();
        child.wait().unwrap();
        let (build, data) = install(&pail, &tester);
        println!("killed after {wait} ms: testers get {build}, {} files lie there", pail.names().len());
        assert!(if build == 74 { data == big } else { data == next });
        if build == 75 { break; }
        if pail.names().len() > whole { broken += 1; }
    }
    assert!(broken > 0, "at least one died in the middle of sending");
    // Both must read build 75 before either can replace it.
    pail.slow.store(0, Relaxed);
    pail.bad.store(0, Relaxed);
    let (big76, big77) = (noise(30, 5_000_000), noise(31, 5_000_000));
    let (gate, reads) = mpsc::channel();
    *pail.feed_reads.lock().unwrap() = Some(gate);
    let (one, two) = (desk.start(76, &big76), desk.start(77, &big77));
    let snapshot = || reads.recv_timeout(Duration::from_secs(30)).expect("waiting for both publishers to read build 75");
    let (first, second) = (snapshot(), snapshot());
    *pail.feed_reads.lock().unwrap() = None;
    first.send(()).unwrap();
    second.send(()).unwrap();
    let (one, two) = (one.wait_with_output().unwrap(), two.wait_with_output().unwrap());
    println!("76: {one:?}\n77: {two:?}");
    assert_ne!(one.status.success(), two.status.success());
    let (loser, winner, assets) = if one.status.success() { (two, 76, big76) } else { (one, 77, big77) };
    assert!(String::from_utf8_lossy(&loser.stderr).contains("Somebody else published"));
    assert!(install(&pail, &tester) == (winner, assets));

    // After two weeks what nobody needs goes, and nothing else.
    let past: String = String::from_utf8(pail.things.lock().unwrap()["past.json"].0.clone()).unwrap();
    let mut past: serde_json::Value = serde_json::from_str(&past).unwrap();
    for p in past.as_array_mut().unwrap() { p["serial"] = 1_000.into(); }
    pail.things.lock().unwrap().insert("past.json".into(), (past.to_string().into_bytes(), true));
    for thing in pail.things.lock().unwrap().values_mut() { thing.1 = true; }
    let before = pail.names().len();
    let last = noise(40, 3_000_000);
    println!("{}", fine(desk.publish(80, &last)));
    assert!(pail.names().len() < before, "{before}");
    assert!(install(&pail, &tester) == (80, last));
    let past: Vec<serde_json::Value> = serde_json::from_slice(&pail.things.lock().unwrap()["past.json"].0).unwrap();
    assert_eq!(past.len(), 3);
    for name in past.iter().flat_map(|p| p["files"].as_array().unwrap()) { assert!(pail.names().contains(&name.as_str().unwrap().to_string())); }
    fs::remove_dir_all(&desk.root).unwrap();
}

/// Somebody has the key of the store, but not the one that signs. The Mac that publishes notices.
#[test]
fn a_store_that_was_changed_is_noticed() {
    let root = std::env::temp_dir().join(format!("heliopause-book-{}", std::process::id()));
    let out = root.join("store");
    fs::create_dir_all(&root).unwrap();
    let desk = Desk { root: root.clone(), address: String::new() };
    let setup = root.join("Setup.exe");
    fs::write(&setup, noise(5, 50_000)).unwrap();
    let publish = |build: u32, launcher: bool, anew: bool| {
        let folder = desk.folder(build, &noise(3, 1_000_000));
        let mut command = Command::new(env!("CARGO_BIN_EXE_publish"));
        command.args(["feed", "--sample", "1", "--out"]).arg(&out).arg("--book").arg(root.join("memory/book.json")).arg("--changes").arg(root.join(format!("changes{build}")));
        if build != 0 { command.arg("--windows").arg(&folder); }
        if launcher { command.arg("--launcher-windows").arg(&setup); }
        if anew { command.args(["--anew", "yes"]); }
        let mut child = command.stdin(Stdio::piped()).stdout(Stdio::piped()).stderr(Stdio::piped()).spawn().unwrap();
        writeln!(child.stdin.take().unwrap(), "{}", BASE64.encode([7; 32])).unwrap();
        let out = child.wait_with_output().unwrap();
        (out.status.success(), String::from_utf8_lossy(&out.stdout).into_owned() + &String::from_utf8_lossy(&out.stderr))
    };
    let good = |(fine, said): (bool, String)| { assert!(fine, "{said}"); said };
    let bad = |(fine, said): (bool, String), why: &str| assert!(!fine && said.contains(why), "{said}");
    good(publish(72, true, false));
    let old = fs::read(out.join(FEED)).unwrap();
    assert!(good(publish(73, false, false)).contains(&format!("launcher {:04}, as before", launcher::LAUNCHER)));

    // An old feed with our own signature lies there again, or none at all.
    let new = fs::read(out.join(FEED)).unwrap();
    fs::write(out.join(FEED), &old).unwrap();
    bad(publish(0, true, false), "older than the one this Mac published last");
    fs::remove_file(out.join(FEED)).unwrap();
    bad(publish(74, true, false), "older than the one this Mac published last");
    fs::write(out.join(FEED), &new).unwrap();

    // The file new testers click is another one.
    let door = out.join("HeliopauseSetup.exe");
    fs::write(&door, b"something else").unwrap();
    bad(publish(74, false, false), "HeliopauseSetup.exe IS NOT THE FILE YOU PUBLISHED");
    good(publish(74, true, true));
    assert!(fs::read(&door).unwrap() == fs::read(&setup).unwrap());

    // Packs with other bytes of the same length are sent again.
    for entry in fs::read_dir(&out).unwrap().flatten().filter(|e| e.file_name().to_string_lossy().starts_with("pack-")) {
        let mut data = fs::read(entry.path()).unwrap();
        for at in (0..data.len()).step_by(5000) { data[at] ^= 1; }
        fs::write(entry.path(), data).unwrap();
    }
    bad(publish(75, false, false), "a release that is taken over needs it");
    good(publish(75, true, false));
    let public = BASE64.encode(ed25519_dalek::SigningKey::from_bytes(&[7; 32]).verifying_key().to_bytes());
    assert!(Command::new(env!("CARGO_BIN_EXE_publish")).arg("check").arg(&out).arg(public).status().unwrap().success());

    // Another Mac does not go on with what it has never seen.
    fs::remove_dir_all(root.join("memory")).unwrap();
    bad(publish(76, true, false), "never published one");
    fs::remove_dir_all(&root).unwrap();
}

/// A bad build is taken back: launchers out there get the files of the one before by themselves, and later the next build.
#[test]
fn a_bad_build_is_taken_back() {
    let root = std::env::temp_dir().join(format!("heliopause-again-{}", std::process::id()));
    let _ = fs::remove_dir_all(&root);
    fs::create_dir_all(&root).unwrap();
    let out = root.join("store");
    let desk = Desk { root: root.clone(), address: String::new() };
    let publish = |build: u32, big: &[u8], again: Option<u32>| {
        let folder = desk.folder(build, big);
        let mut command = Command::new(env!("CARGO_BIN_EXE_publish"));
        command.args(["feed", "--out"]).arg(&out).arg("--windows").arg(&folder).arg("--changes").arg(root.join(format!("changes{build}")));
        if let Some(bad) = again { command.args(["--build", &build.to_string(), "--again", &bad.to_string()]); }
        let mut child = command.stdin(Stdio::piped()).stdout(Stdio::piped()).stderr(Stdio::piped()).spawn().unwrap();
        writeln!(child.stdin.take().unwrap(), "{}", BASE64.encode([7; 32])).unwrap();
        child.wait_with_output().unwrap()
    };
    let refused = |out: Output, why: &str| { let said = String::from_utf8_lossy(&out.stderr).into_owned(); assert!(!out.status.success() && said.contains(why), "{said}"); };
    let player = |name: &str| { let mut b = Bench::new(name); b.store.system = "windows".into(); b };
    let show = |b: &Bench| *b.host.files.lock().unwrap() = fs::read_dir(&out).unwrap().flatten().map(|e| (e.file_name().into_string().unwrap(), fs::read(e.path()).unwrap())).collect();
    let plays = |b: &Bench, number: u32, big: &[u8]| { let now = b.store.current().unwrap(); b.store.ready(&now).unwrap(); assert_eq!(now.release.build, number); assert!(fs::read(now.folder.join("Game_Data/big.assets")).unwrap() == big); };
    let (good, bad, next) = (noise(3, 3_000_000), noise(4, 3_000_000), noise(5, 3_000_000));
    // One takes every build, one went back by hand, one was away while the bad build was out, one comes later.
    let (every, back, away, late) = (player("again-every"), player("again-back"), player("again-away"), player("again-late"));

    fine(publish(165, &good, None));
    for b in [&every, &back, &away] { show(b); assert!(b.go().unwrap()); }
    fine(publish(166, &bad, None));
    for b in [&every, &back] { show(b); assert!(b.go().unwrap()); plays(b, 166, &bad); }
    back.store.go_back().unwrap();

    refused(publish(165, &good, None), "older than the one in the feed");
    refused(publish(165, &good, Some(165)), "cannot take the place");
    refused(publish(164, &good, Some(165)), "older than the one in the feed");
    fine(publish(165, &good, Some(166)));
    for b in [&every, &back, &away, &late] {
        show(b);
        b.sent();
        assert!(b.go().unwrap());
        plays(b, 166, &good);
        assert_eq!(b.store.current().unwrap().release.notes, ["This is build 0165 again", "One", "Two", "Three"]);
        assert!(!b.go().unwrap(), "it comes once");
    }
    assert!(every.sent() < 100_000, "the good files still lie on the computer");

    fine(publish(167, &next, None));
    for b in [&every, &back, &away, &late] { show(b); assert!(b.go().unwrap()); plays(b, 167, &next); }
    fs::remove_dir_all(&root).unwrap();
}

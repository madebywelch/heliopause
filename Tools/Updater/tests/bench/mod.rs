//! A host that behaves badly when it is told to, and a computer with a launcher folder, for the tests.
#![allow(dead_code)]
use base64::{engine::general_purpose::STANDARD as BASE64, Engine};
use ed25519_dalek::{Signer, SigningKey};
use launcher::{download::Download, feed::*, net::Net, store::{self, Store}, trouble::Trouble};
use std::{collections::{BTreeMap, HashMap}, fs, io::{Read, Write}, net::{TcpListener, TcpStream}, path::PathBuf,
    sync::{atomic::{AtomicBool, AtomicU64, AtomicUsize, Ordering::Relaxed}, Arc, Mutex}, time::{Duration, Instant}};

pub type Files = Vec<(&'static str, Vec<u8>)>;
type Known = (String, u64, u32, u32);

#[derive(Default)]
pub struct Host {
    pub files: Mutex<HashMap<String, Vec<u8>>>,
    /// Serves from this folder too, for real builds.
    pub folder: Option<PathBuf>,
    pub sent: AtomicU64,
    pub asked: AtomicU64,
    pub lines: AtomicU64,
    /// Closes the line after so many bytes.
    pub cut: AtomicUsize,
    /// Knows no ranges.
    pub plain: AtomicBool,
    pub status: AtomicUsize,
    /// Answers everything but the feed with the login page of a hotel.
    pub hotel: AtomicBool,
    /// This one file cannot be had.
    pub busy: Mutex<String>,
    /// The next answers stop in the middle and stay silent.
    pub silent: AtomicUsize,
    pub silent_waits: Mutex<Vec<Duration>>,
    /// Of a hundred answers so many are wrong in some way.
    pub storm: AtomicU64,
    pub chance: AtomicU64,
    pub next: AtomicUsize,
    /// Bytes a second for all lines together, and the way to the host and back in milliseconds.
    pub speed: AtomicU64,
    pub far: AtomicU64,
    pub free: Mutex<Option<Instant>>,
    /// What went wrong on purpose, and how often.
    pub faults: Mutex<BTreeMap<&'static str, u64>>,
}

/// Numbers by chance that are the same in every run.
pub fn dice(seed: &AtomicU64) -> u64 {
    let mut x = seed.fetch_add(0x9E3779B97F4A7C15, Relaxed).wrapping_add(0x9E3779B97F4A7C15);
    x = (x ^ (x >> 30)).wrapping_mul(0xBF58476D1CE4E5B9);
    x = (x ^ (x >> 27)).wrapping_mul(0x94D049BB133111EB);
    x ^ (x >> 31)
}

pub fn noise(seed: u32, length: usize) -> Vec<u8> {
    let mut out = Vec::with_capacity(length + 32);
    let mut i = 0u32;
    while out.len() < length { out.extend(blake3::hash(&[seed.to_le_bytes(), i.to_le_bytes()].concat()).as_bytes()); i += 1; }
    out.truncate(length);
    out
}

impl Host {
    pub fn open(self) -> (Arc<Host>, u16) {
        let host = Arc::new(self);
        let listener = TcpListener::bind("127.0.0.1:0").unwrap();
        let port = listener.local_addr().unwrap().port();
        let served = host.clone();
        std::thread::spawn(move || for stream in listener.incoming().flatten() {
            let host = served.clone();
            host.lines.fetch_add(1, Relaxed);
            std::thread::spawn(move || { let mut stream = stream; let _ = stream.set_nodelay(true); while host.answer(&mut stream).is_some() {} });
        });
        (host, port)
    }

    fn read(&self, name: &str, range: Option<(usize, usize)>) -> Option<(Vec<u8>, usize)> {
        if let Some(file) = self.files.lock().unwrap().get(name) {
            let (a, b) = range.unwrap_or((0, file.len()));
            return Some((file[a..b.min(file.len())].to_vec(), file.len()));
        }
        let mut file = fs::File::open(self.folder.as_ref()?.join(name)).ok()?;
        let all = file.metadata().ok()?.len() as usize;
        let (a, b) = range.unwrap_or((0, all));
        let mut data = vec![0; b.min(all) - a];
        std::io::Seek::seek(&mut file, std::io::SeekFrom::Start(a as u64)).ok()?;
        file.read_exact(&mut data).ok()?;
        Some((data, all))
    }

    /// One question and its answer. Nothing means that the line is closed.
    fn answer(&self, stream: &mut TcpStream) -> Option<()> {
        let mut head = Vec::new();
        let mut byte = [0];
        while !head.ends_with(b"\r\n\r\n") { if stream.read(&mut byte).unwrap_or(0) == 0 { return None; } head.push(byte[0]); }
        let head = String::from_utf8(head).unwrap();
        self.asked.fetch_add(1, Relaxed);
        let name = head.split_whitespace().nth(1).unwrap().trim_start_matches('/').split('?').next().unwrap().to_string();
        let plain = self.plain.load(Relaxed);
        let range = head.lines().find_map(|l| l.to_lowercase().strip_prefix("range: bytes=").map(str::to_string)).filter(|_| !plain)
            .and_then(|r| r.split_once('-').map(|(a, b)| (a.parse::<usize>().unwrap(), b.parse::<usize>().unwrap() + 1)));
        std::thread::sleep(Duration::from_millis(self.far.load(Relaxed)));

        let fault = if dice(&self.chance) % 100 < self.storm.load(Relaxed) {
            ["drop", "delay", "cut", "bytes", "403", "429", "500", "503", "page", "other part"][self.next.fetch_add(1, Relaxed) % 10]
        } else { "" };
        if !fault.is_empty() { *self.faults.lock().unwrap().entry(fault).or_default() += 1; }
        let page = (b"<html><body>Welcome to our hotel. Please log in.</body></html>".repeat(2000), "text/html; charset=utf-8");
        let status = self.status.load(Relaxed);
        let mut more = String::new();
        let (line, mut body, kind) = match (self.read(&name, range), fault) {
            _ if status != 0 => (format!("{status} Off"), vec![], ""),
            _ if *self.busy.lock().unwrap() == name => ("503 Busy".into(), vec![], ""),
            (_, "drop") => return None,
            (_, "403" | "500") => (format!("{fault} No"), page.0, page.1),
            (_, "429" | "503") => { more = "Retry-After: 1\r\n".into(); (format!("{fault} Later"), vec![], "") }
            (_, "page") => ("200 OK".into(), page.0, page.1),
            _ if self.hotel.load(Relaxed) && name != FEED => ("200 OK".into(), page.0, page.1),
            (None, _) => ("404 Not Found".into(), page.0, page.1),
            (Some((data, all)), _) => match range {
                Some((a, _)) => {
                    let a = if fault == "other part" { a + 1 } else { a };
                    more = format!("Content-Range: bytes {a}-{}/{all}\r\n", a + data.len() - 1);
                    ("206 Partial Content".into(), data, "application/octet-stream")
                }
                None => ("200 OK".into(), data, "application/octet-stream"),
            },
        };
        match fault {
            "delay" => std::thread::sleep(Duration::from_millis(dice(&self.chance) % 400)),
            "bytes" if !body.is_empty() => { let at = dice(&self.chance) as usize % body.len(); body[at] ^= 1 << (dice(&self.chance) % 8); }
            _ => {}
        }
        write!(stream, "HTTP/1.1 {line}\r\nContent-Length: {}\r\nContent-Type: {kind}\r\n{more}\r\n", body.len()).ok()?;
        let stop = if fault == "cut" && !body.is_empty() { dice(&self.chance) as usize % body.len() } else { usize::MAX };
        let mut gone = 0;
        for (index, part) in body.chunks(16384).enumerate() {
            let cut = self.cut.load(Relaxed);
            if gone >= stop || cut != 0 && self.sent.load(Relaxed) as usize >= cut { return None; }
            if index == 1 && self.silent.try_update(Relaxed, Relaxed, |n| n.checked_sub(1)).is_ok() {
                // Wait for the client to abandon the partial response. Bound even a broken client.
                let start = Instant::now();
                stream.set_read_timeout(Some(Duration::from_secs(40))).unwrap();
                let closed = match stream.read(&mut byte) {
                    Ok(0) => true,
                    Err(e) => e.kind() == std::io::ErrorKind::ConnectionReset,
                    _ => false,
                };
                let wait = if closed { start.elapsed() } else { Duration::MAX };
                self.silent_waits.lock().unwrap().push(wait);
                return None;
            }
            let speed = self.speed.load(Relaxed);
            if speed > 0 {
                // All lines share one pipe.
                let until = { let mut free = self.free.lock().unwrap(); let from = free.unwrap_or(Instant::now()).max(Instant::now()); let end = from + Duration::from_secs_f64(part.len() as f64 / speed as f64); *free = Some(end); end };
                std::thread::sleep(until.saturating_duration_since(Instant::now()));
            }
            stream.write_all(part).ok()?;
            gone += part.len();
            self.sent.fetch_add(part.len() as u64, Relaxed);
        }
        Some(())
    }
}

pub struct Bench { pub host: Arc<Host>, pub port: u16, pub net: Net, pub key: SigningKey, pub root: PathBuf, pub store: Store, known: Mutex<HashMap<String, Known>>, serial: AtomicU64 }

impl Bench {
    pub fn new(name: &str) -> Bench {
        let (host, port) = Host::default().open();
        let key = SigningKey::from_bytes(&[7; 32]);
        let root = std::env::temp_dir().join(format!("heliopause-test-{}-{name}", std::process::id()));
        let _ = fs::remove_dir_all(&root);
        let store = Store::new(root, vec![key.verifying_key()], "test").unwrap();
        Bench { port, net: Net::new(&format!("http://127.0.0.1:{port}")).unwrap(), host, key, root: store.root.clone(), store, known: Default::default(), serial: AtomicU64::new(100) }
    }

    /// Pieces of 100,000 bytes. Where the cuts are is the business of the one who publishes.
    pub fn publish(&self, build: u32, files: &[(&str, Vec<u8>)]) -> (Envelope, Release) {
        let mut known = self.known.lock().unwrap();
        let (mut list, mut pack, mut fresh) = (List::default(), Vec::new(), Vec::<(String, u64, u32, u32)>::new());
        for (_, data) in files {
            for part in data.chunks(100_000) {
                let id = mark(part);
                if known.contains_key(&id) || fresh.iter().any(|(i, ..)| *i == id) { continue; }
                let packed = ruzstd::encoding::compress_to_vec(part, ruzstd::encoding::CompressionLevel::Fastest);
                fresh.push((id, pack.len() as u64, packed.len() as u32, part.len() as u32));
                pack.extend(packed);
            }
        }
        let name = format!("pack-{build}.bin");
        for (id, at, packed, bytes) in fresh { known.insert(id, (name.clone(), at, packed, bytes)); }
        self.host.files.lock().unwrap().insert(name, pack);
        for (path, data) in files {
            let pieces = data.chunks(100_000).map(|part| {
                let id = mark(part);
                let (pack, offset, packed, bytes) = known[&id].clone();
                let size = self.host.files.lock().unwrap()[&pack].len() as u64;
                let at = list.packs.iter().position(|p| p.name == pack).unwrap_or_else(|| { list.packs.push(Pack { name: pack, bytes: size }); list.packs.len() - 1 });
                list.pieces.push(Piece { hash: id, bytes, pack: at as u32, offset, packed });
                list.pieces.len() as u32 - 1
            }).collect();
            list.files.push(Item { path: path.to_string(), program: path.ends_with(".exe") || path.ends_with("Heliopause"), link: None, pieces });
        }
        self.sign(build, &list, files[0].0)
    }
    pub fn sign(&self, build: u32, list: &List, run: &str) -> (Envelope, Release) {
        let packed = ruzstd::encoding::compress_to_vec(serde_json::to_vec(list).unwrap().as_slice(), ruzstd::encoding::CompressionLevel::Fastest);
        let release = Release { build, list: format!("list-{build}.zst"), hash: hash(&packed), bytes: list.files.iter().map(|f| list.size(f)).sum(), load: 1, run: run.into(), notes: vec![] };
        self.host.files.lock().unwrap().insert(release.list.clone(), packed);
        let feed = Feed { format: 1, serial: self.serial.fetch_add(1, Relaxed), needs: 0, games: BTreeMap::from([("test".into(), release.clone())]), launchers: BTreeMap::new(), place: None };
        let payload = serde_json::to_vec(&feed).unwrap();
        let envelope = Envelope { payload: BASE64.encode(&payload), signature: BASE64.encode(self.key.sign(&payload).to_bytes()) };
        self.host.files.lock().unwrap().insert(FEED.into(), serde_json::to_vec(&envelope).unwrap());
        (envelope, release)
    }

    /// A feed with nothing but a launcher for this system.
    pub fn publish_launcher(&self, number: u32, files: &[(&str, Vec<u8>)]) -> Release {
        let (envelope, release) = self.publish(number, files);
        self.change(&envelope, |feed| { feed.games.clear(); feed.launchers.insert(SYSTEM.into(), release.clone()); });
        release
    }
    /// Signs a changed feed and puts it there.
    pub fn change(&self, envelope: &Envelope, change: impl FnOnce(&mut Feed)) -> Envelope {
        let mut feed = open(envelope, &[self.key.verifying_key()]).unwrap();
        change(&mut feed);
        let payload = serde_json::to_vec(&feed).unwrap();
        let envelope = Envelope { payload: BASE64.encode(&payload), signature: BASE64.encode(self.key.sign(&payload).to_bytes()) };
        self.host.files.lock().unwrap().insert(FEED.into(), serde_json::to_vec(&envelope).unwrap());
        envelope
    }

    /// What the launcher does when it opens, without the window.
    pub fn update(&self, download: &Download) -> Result<bool, Trouble> {
        let envelope = self.net.feed()?;
        let feed = open(&envelope, &self.store.keys)?;
        let Some(release) = self.store.offer(&feed, false)? else { return Ok(false) };
        let (id, builds) = (store::id(&release), self.store.builds());
        let folder = builds.join(&id);
        let part = if folder.is_dir() { folder } else { builds.join(format!("{id}.part")) };
        download.start(&release, &part)?;
        self.store.commit(&release, &envelope)?;
        Ok(true)
    }
    pub fn go(&self) -> Result<bool, Trouble> { self.update(&Download::new(self.net.clone())) }
    pub fn plays(&self, build: u32, files: &[(&str, Vec<u8>)]) {
        let now = self.store.current().expect("a build");
        assert_eq!(now.release.build, build);
        self.store.ready(&now).unwrap();
        for (path, data) in files { assert!(fs::read(now.folder.join(path)).unwrap() == *data, "{path} of {build}"); }
    }
    pub fn sent(&self) -> u64 { self.host.sent.swap(0, Relaxed) }
}
impl Drop for Bench { fn drop(&mut self) { let _ = fs::remove_dir_all(&self.root); } }

pub fn first() -> Files { vec![("Game.exe", noise(1, 250_000)), ("Game_Data/big.assets", noise(2, 5_000_000)), ("Game_Data/a/small.txt", b"hello".to_vec()), ("Game_Data/empty", vec![])] }
pub fn second() -> Files {
    let mut files = first();
    files[1].1.splice(2_000_000..2_100_000, noise(3, 100_000));
    files[2].1 = b"hello again".to_vec();
    files.push(("Game_Data/new.bin", noise(4, 300_000)));
    files
}

//! Makes a build in its own folder: from files that are already here, then from the feed. The folder itself is the memory:
//! whatever lies in it with the right hash is done. Going on after a break and repairing are therefore the same work.
use crate::{feed::*, net::{broke, Net}, platform, store::{patient, same, write_whole}, trouble::{Kind, Trouble}};
use std::{collections::{BTreeMap, HashMap, VecDeque}, fs, hash::{BuildHasher, Hasher}, io::{self, Read, Seek, SeekFrom, Write}, path::{Path, PathBuf},
    sync::{atomic::{AtomicBool, AtomicU64, Ordering::Relaxed}, Condvar, Mutex}, time::{Duration, Instant}};

/// Lines at the same time. More do not help at home, fewer leave a fast line half empty when the host is far away.
const WORKERS: usize = 6;
/// Seconds one request should take. Short, so that a line that died costs little and a slow one is noticed.
const STEP: f64 = 4.0;
/// Two pieces with less than this between them come with one request.
const GAP: u64 = 32 * 1024;
/// Room that stays free on the disk.
pub const SPARE: u64 = 200_000_000;

/// What the window can show, and what it can ask for.
#[derive(Default)]
pub struct Progress {
    /// Bytes read again from the disk, of how many. Before the first byte is loaded.
    pub looked: AtomicU64,
    pub to_look: AtomicU64,
    pub loaded: AtomicU64,
    pub to_load: AtomicU64,
    pub finishing: AtomicBool,
    /// Stop at the next piece.
    pub stop: AtomicBool,
    /// Wait: somebody asked for it, or the game runs.
    pub asked: AtomicBool,
    pub playing: AtomicBool,
    /// The connection is gone at the moment and is tried again.
    pub offline: Mutex<Option<Trouble>>,
}

impl Progress {
    pub fn begin(&self) {
        for counter in [&self.looked, &self.to_look, &self.loaded, &self.to_load] { counter.store(0, Relaxed); }
        self.finishing.store(false, Relaxed);
        self.stop.store(false, Relaxed);
        self.say(None);
    }
    pub fn paused(&self) -> bool { self.asked.load(Relaxed) || self.playing.load(Relaxed) }
    fn say(&self, trouble: Option<Trouble>) { *self.offline.lock().unwrap() = trouble; }
    /// Waits as long as there is a pause.
    fn stopped(&self) -> Result<(), Trouble> {
        while self.paused() && !self.stop.load(Relaxed) { std::thread::sleep(Duration::from_millis(100)); }
        if self.stop.load(Relaxed) { Err(crate::download::stopped()) } else { Ok(()) }
    }
    /// A pause between two tries. It ends early when somebody closes the window.
    fn rest(&self, time: Duration) {
        let until = Instant::now() + time;
        while Instant::now() < until && !self.stop.load(Relaxed) { std::thread::sleep(Duration::from_millis(50)); }
    }
}

/// Tries that failed one after the other, and what follows from them. One for every line.
#[derive(Default)]
struct Tries { fails: u32, gone: u32, spoiled: u32 }
impl Tries {
    /// How long to wait before the next try, or nothing when another try cannot help.
    fn after(&mut self, trouble: &Trouble) -> Option<Duration> {
        match trouble.kind {
            // Everything goes online before the feed that names it. What is missing now was cleared away.
            Kind::Gone => { self.gone += 1; if self.gone > 3 { return None; } }
            Kind::Spoiled => { self.spoiled += 1; return (self.spoiled <= 5).then_some(Duration::from_millis(300)); }
            _ if !trouble.passes() => return None,
            _ => {}
        }
        self.fails += 1;
        let most = 500u64 << (self.fails - 1).min(5);
        // Between half and all of it, by chance, so that not everybody comes back in the same second.
        let chance = std::collections::hash_map::RandomState::new().build_hasher().finish() % 1000;
        Some(Duration::from_millis((most / 2 + most * chance / 2000).max(trouble.wait.min(120) * 1000)))
    }
    /// A line that brought nothing gets more time, down to a few hundred bytes a second.
    fn patience(&self) -> Duration { Duration::from_secs(15 << self.fails.min(4)) }
}

/// One place where a piece has to go.
type Places = Vec<(usize, u64)>;

struct Files<'a> { folder: &'a Path, items: &'a [Item], open: Option<(usize, fs::File)> }
impl Files<'_> {
    fn write(&mut self, places: &Places, data: &[u8]) -> Result<(), Trouble> {
        for &(item, at) in places {
            let path = self.folder.join(&self.items[item].path);
            if self.open.as_ref().map(|o| o.0) != Some(item) {
                self.open = None;
                let mut file = None;
                patient(&path, || { file = Some(fs::OpenOptions::new().write(true).open(&path)?); Ok(()) })?;
                self.open = file.map(|f| (item, f));
            }
            let file = &mut self.open.as_mut().unwrap().1;
            file.seek(SeekFrom::Start(at)).and_then(|_| file.write_all(data)).map_err(|e| Trouble::at(&path, e))?;
        }
        Ok(())
    }
}

/// Fetches the list of a release, or takes the one that is here.
pub fn get_list(net: &Net, release: &Release, at: &Path, progress: &Progress) -> Result<List, Trouble> {
    if let Ok(list) = fs::read(at).map_err(Trouble::from).and_then(|data| read_list(&data, release)) { return Ok(list); }
    let mut tries = Tries::default();
    loop {
        progress.stopped()?;
        // Bytes with another hash are asked for again. The right bytes with nonsense in them stay nonsense.
        let whole = |data: Vec<u8>| if hash(&data) == release.hash { Ok(data) } else { Err(Trouble::spoiled(format!("{} does not match the feed", release.list))) };
        match net.whole(&release.list, LIST_LIMIT, tries.spoiled, tries.patience()).and_then(whole) {
            Ok(data) => {
                let list = read_list(&data, release)?;
                progress.say(None);
                fs::create_dir_all(at.parent().unwrap()).map_err(|e| Trouble::at(at, e))?;
                write_whole(at, &data)?;
                return Ok(list);
            }
            Err(trouble) => {
                let Some(pause) = tries.after(&trouble) else { return Err(trouble) };
                if tries.fails > 1 { progress.say(Some(trouble)); }
                progress.rest(pause);
            }
        }
    }
}

/// Older folders that may hold pieces: every `NAME.list` with its folder NAME or NAME.part.
fn neighbours(builds: &Path, own: &Path) -> Vec<(PathBuf, List)> {
    let mut found = Vec::new();
    for entry in fs::read_dir(builds).into_iter().flatten().flatten() {
        let path = entry.path();
        if path.extension().is_none_or(|e| e != "list") { continue; }
        // Every piece taken from here is hashed, so the paper itself needs no proof, only bounds.
        let Some(list) = fs::read(&path).ok().and_then(|d| unpack(&d, LIST_LIMIT).ok()).and_then(|d| serde_json::from_slice::<List>(&d).ok()) else { continue };
        if !list.files.iter().all(|f| safe_path(&f.path)) || list.pieces.iter().any(|p| p.bytes > PIECE_LIMIT) { continue; }
        for folder in [path.with_extension(""), path.with_extension("part")] {
            if folder != own && folder.is_dir() { found.push((folder, list.clone())); }
        }
    }
    found
}

/// Reads pieces from older builds. Neighbours in the new build were neighbours in the old one, so the file stays open.
struct Source<'a> { parts: HashMap<&'a str, (usize, u64)>, paths: Vec<PathBuf>, open: Option<(usize, fs::File)> }
impl Source<'_> {
    fn read(&mut self, piece: &Piece, into: &mut [u8]) -> bool {
        let Some(&(path, at)) = self.parts.get(piece.hash.as_str()) else { return false };
        if self.open.as_ref().map(|o| o.0) != Some(path) { self.open = fs::File::open(&self.paths[path]).ok().map(|f| (path, f)); }
        let Some((_, file)) = &mut self.open else { return false };
        file.seek(SeekFrom::Start(at)).and_then(|_| file.read_exact(into)).is_ok() && mark(into) == piece.hash
    }
}

/// Brings `folder` to exactly the state of `list`. Returns only when every byte was checked and lies on the disk.
pub fn make(net: &Net, list: &List, folder: &Path, builds: &Path, progress: &Progress) -> Result<(), Trouble> {
    let total: u64 = list.files.iter().map(|f| list.size(f)).sum();
    progress.to_look.store(total, Relaxed);
    fs::create_dir_all(folder).map_err(|e| Trouble::at(folder, e))?;

    let old = neighbours(builds, folder);
    let mut whole: HashMap<Vec<&str>, PathBuf> = HashMap::new();
    let mut source = Source { parts: HashMap::new(), paths: vec![], open: None };
    for (from, paper) in &old {
        for item in paper.files.iter().filter(|f| f.link.is_none()) {
            let path = from.join(&item.path);
            whole.entry(paper.names(item)).or_insert_with(|| path.clone());
            let mut at = 0;
            for &i in &item.pieces {
                let piece = &paper.pieces[i as usize];
                source.parts.entry(&piece.hash).or_insert((source.paths.len(), at));
                at += piece.bytes as u64;
            }
            source.paths.push(path);
        }
    }

    // Room for everything that will be new on the disk. Files taken over whole need none.
    let fresh: u64 = list.files.iter().filter(|f| f.link.is_none()).map(|f| match fs::symlink_metadata(folder.join(&f.path)) {
        Ok(meta) => list.size(f).saturating_sub(platform::held(&meta)),
        Err(_) if whole.contains_key(&list.names(f)) => 0,
        Err(_) => list.size(f),
    }).sum();
    let free = platform::free(folder);
    if fresh > 0 && free < fresh + SPARE { return Err(Trouble::room(fresh + SPARE - free)); }

    let mut wanted: BTreeMap<u32, Places> = BTreeMap::new();
    let mut touched: Vec<usize> = Vec::new();
    let mut data = Vec::new();
    for (index, item) in list.files.iter().enumerate() {
        progress.stopped()?;
        let path = folder.join(&item.path);
        let size = list.size(item);
        if let Some(parent) = path.parent() { fs::create_dir_all(parent).map_err(|e| Trouble::at(parent, e))?; }
        if let Some(target) = &item.link { platform::link(target, &path)?; continue; }
        let looked = progress.looked.load(Relaxed);
        let here = fs::symlink_metadata(&path).ok();
        if here.as_ref().is_some_and(|m| !m.is_file()) { return Err(Trouble::new(Kind::Other, format!("{} is not a file", path.display()))); }
        if here.is_none() {
            if let Some(from) = whole.get(&list.names(item)) {
                if let Ok(copied) = platform::take(from, &path) {
                    if same(&path, item, list)? {
                        platform::program(&path, item.program)?;
                        if copied { touched.push(index); }
                        progress.looked.store(looked + size, Relaxed);
                        continue;
                    }
                    patient(&path, || fs::remove_file(&path))?;
                }
            }
        }
        let mut opened = None;
        patient(&path, || { opened = Some(fs::OpenOptions::new().read(true).write(true).create(true).truncate(false).open(&path)?); Ok(()) })?;
        let file = opened.unwrap();
        if file.metadata().map_err(|e| Trouble::at(&path, e))?.len() != size { file.set_len(size).map_err(|e| Trouble::at(&path, e))?; touched.push(index); }
        platform::program(&path, item.program)?;
        let mut reader = &file;
        let mut at = 0u64;
        for &i in &item.pieces {
            progress.stopped()?;
            let piece = &list.pieces[i as usize];
            data.resize(piece.bytes as usize, 0);
            let there = here.is_some() && reader.seek(SeekFrom::Start(at)).is_ok() && reader.read_exact(&mut data).is_ok() && mark(&data) == piece.hash;
            if !there {
                if touched.last() != Some(&index) { touched.push(index); }
                if source.read(piece, &mut data) { reader.seek(SeekFrom::Start(at)).and_then(|_| reader.write_all(&data)).map_err(|e| Trouble::at(&path, e))?; }
                else { wanted.entry(i).or_default().push((index, at)); }
            }
            at += piece.bytes as u64;
            progress.looked.store(looked + at, Relaxed);
        }
    }
    drop(source);

    let mut order: Vec<u32> = wanted.keys().copied().collect();
    order.sort_by_key(|&i| (list.pieces[i as usize].pack, list.pieces[i as usize].offset));
    progress.to_load.store(order.iter().map(|&i| list.pieces[i as usize].packed as u64).sum(), Relaxed);
    if !order.is_empty() { load(net, list, folder, order.into(), &wanted, progress)?; }

    progress.finishing.store(true, Relaxed);
    for &index in &touched {
        progress.stopped()?;
        let path = folder.join(&list.files[index].path);
        fs::OpenOptions::new().write(true).open(&path).and_then(|f| f.sync_all()).map_err(|e| Trouble::at(&path, e))?;
    }
    Ok(())
}

impl List { fn names(&self, item: &Item) -> Vec<&str> { item.pieces.iter().map(|&i| self.pieces[i as usize].hash.as_str()).collect() } }

/// Pieces that lie side by side in one pack, up to `want` bytes. They come with one request.
fn next_run(list: &List, queue: &mut VecDeque<u32>, want: u64) -> VecDeque<u32> {
    let mut run = VecDeque::new();
    let Some(first) = queue.front().map(|&i| &list.pieces[i as usize]) else { return run };
    let mut end = first.offset;
    while let Some(&i) = queue.front() {
        let piece = &list.pieces[i as usize];
        if piece.pack != first.pack || piece.offset < end || piece.offset - end > GAP { break; }
        if !run.is_empty() && piece.offset + piece.packed as u64 - first.offset > want { break; }
        end = piece.offset + piece.packed as u64;
        run.push_back(i);
        queue.pop_front();
    }
    run
}

fn load(net: &Net, list: &List, folder: &Path, queue: VecDeque<u32>, wanted: &BTreeMap<u32, Places>, progress: &Progress) -> Result<(), Trouble> {
    struct Shared { queue: VecDeque<u32>, busy: usize, end: Option<Trouble>, alive: Instant }
    let shared = Mutex::new(Shared { queue, busy: 0, end: None, alive: Instant::now() });
    let turn = Condvar::new();
    let work = || {
        let mut files = Files { folder, items: &list.files, open: None };
        let mut tries = Tries::default();
        let mut want = 1_000_000u64;
        loop {
            let ready = progress.stopped();
            let mut run = {
                let mut s = shared.lock().unwrap();
                if let Err(trouble) = ready { s.end.get_or_insert(trouble); turn.notify_all(); return; }
                loop {
                    if s.end.is_some() || s.queue.is_empty() && s.busy == 0 { turn.notify_all(); return; }
                    if !s.queue.is_empty() { break; }
                    // The others may still give something back.
                    s = turn.wait_timeout(s, Duration::from_millis(500)).unwrap().0;
                }
                s.busy += 1;
                next_run(list, &mut s.queue, want)
            };
            let begin = Instant::now();
            let sum = |run: &VecDeque<u32>| run.iter().map(|&i| list.pieces[i as usize].packed as u64).sum::<u64>();
            let all = sum(&run);
            let result = fetch(net, list, &mut run, wanted, &mut files, progress, &tries);
            let got = all - sum(&run);
            if got > 0 {
                want = ((got as f64 / begin.elapsed().as_secs_f64().max(0.01) * STEP) as u64).clamp(65_536, 16_000_000);
                tries = Tries { spoiled: tries.spoiled, ..Tries::default() };
            }
            let mut pause = None;
            {
                let mut s = shared.lock().unwrap();
                s.busy -= 1;
                while let Some(i) = run.pop_back() { s.queue.push_front(i); }
                if got > 0 { s.alive = Instant::now(); progress.say(None); }
                if let Err(trouble) = result {
                    // The connection is tried again for as long as the window is open. The window says so once nothing moves.
                    pause = tries.after(&trouble);
                    if pause.is_none() { s.end.get_or_insert(trouble); }
                    else if s.alive.elapsed() > Duration::from_secs(3) { progress.say(Some(trouble)); }
                }
            }
            turn.notify_all();
            if let Some(pause) = pause { progress.rest(pause); }
        }
    };
    std::thread::scope(|scope| for _ in 0..WORKERS.min(wanted.len()) { scope.spawn(work); });
    progress.say(None);
    shared.into_inner().unwrap().end.map_or(Ok(()), Err)
}

/// Loads one run. Pieces leave the run once they are checked and written, so a break costs at most one piece.
fn fetch(net: &Net, list: &List, run: &mut VecDeque<u32>, wanted: &BTreeMap<u32, Places>, files: &mut Files, progress: &Progress, tries: &Tries) -> Result<(), Trouble> {
    let first = &list.pieces[run[0] as usize];
    let last = &list.pieces[run[run.len() - 1] as usize];
    let mut at = first.offset;
    let mut body = net.part(&list.packs[first.pack as usize], at, last.offset + last.packed as u64, tries.spoiled, tries.patience())?;
    let mut data = Vec::new();
    while let Some(&i) = run.front() {
        // Nobody holds a line open through a pause. The rest goes back to the others.
        if progress.paused() || progress.stop.load(Relaxed) { return Ok(()); }
        let piece = &list.pieces[i as usize];
        io::copy(&mut (&mut body).take(piece.offset - at), &mut io::sink()).map_err(broke)?;
        data.resize(piece.packed as usize, 0);
        let mut filled = 0;
        while filled < data.len() {
            if progress.stop.load(Relaxed) { progress.loaded.fetch_sub(filled as u64, Relaxed); return Ok(()); }
            let to = (filled + 65536).min(data.len());
            let n = match body.read(&mut data[filled..to]) { Ok(0) => Err(io::ErrorKind::UnexpectedEof.into()), other => other };
            match n {
                Ok(n) => { filled += n; progress.loaded.fetch_add(n as u64, Relaxed); }
                Err(e) if e.kind() == io::ErrorKind::Interrupted => {}
                Err(e) => { progress.loaded.fetch_sub(filled as u64, Relaxed); return Err(broke(e)); }
            }
        }
        at = piece.offset + piece.packed as u64;
        let plain = unpack(&data, PIECE_LIMIT as u64).ok().filter(|p| mark(p) == piece.hash);
        let done = match &plain {
            Some(plain) => files.write(&wanted[&i], plain),
            None => Err(Trouble::spoiled(format!("piece {} of {}", i, list.packs[piece.pack as usize].name))),
        };
        if let Err(trouble) = done { progress.loaded.fetch_sub(piece.packed as u64, Relaxed); return Err(trouble); }
        run.pop_front();
    }
    Ok(())
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn pauses_grow_and_end() {
        let mut tries = Tries::default();
        let times: Vec<u64> = (0..12).map(|_| tries.after(&Trouble::new(Kind::Offline, "")).unwrap().as_millis() as u64).collect();
        assert!(times[0] >= 250 && times[0] <= 500 && times[11] >= 8000 && times[11] <= 16000, "{times:?}");
        assert_eq!(tries.patience(), Duration::from_secs(240));
        assert!(tries.after(&Trouble { wait: 40, ..Trouble::new(Kind::NoAnswer, "") }).unwrap() >= Duration::from_secs(40));
        assert!(tries.after(&Trouble { wait: 99999, ..Trouble::new(Kind::NoAnswer, "") }).unwrap() <= Duration::from_secs(120));
        let ends = |kind| { let mut tries = Tries::default(); (0..99).position(|_| tries.after(&Trouble::new(kind, "")).is_none()) };
        assert_eq!([ends(Kind::Gone), ends(Kind::Spoiled), ends(Kind::DiskFull), ends(Kind::Clock), ends(Kind::NoAnswer), ends(Kind::Login)], [Some(3), Some(5), Some(0), Some(0), None, None]);
    }
    #[test]
    fn runs_follow_the_pack() {
        let piece = |pack, offset| Piece { hash: String::new(), bytes: 1000, pack, offset, packed: 1000 };
        let list = List { pieces: vec![piece(0, 0), piece(0, 1000), piece(0, 9000), piece(0, 99_000), piece(1, 0), piece(1, 1000)], ..List::default() };
        let mut queue: VecDeque<u32> = (0..6).collect();
        assert_eq!(next_run(&list, &mut queue, 1_000_000), [0, 1, 2]);
        assert_eq!(next_run(&list, &mut queue, 1_000_000), [3]);
        assert_eq!(next_run(&list, &mut queue, 10), [4], "never empty");
        assert_eq!(next_run(&list, &mut queue, 10), [5]);
    }
}

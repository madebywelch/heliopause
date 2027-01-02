//! The folder of the launcher. Every build has a folder of its own under `builds`, and `state.json` says which one is played.
//! A build is made beside the played one and takes its place in a single step, so a half finished one is never played.
use crate::{feed::*, platform, trouble::{Kind, Trouble}};
use ed25519_dalek::VerifyingKey;
use serde::{Deserialize, Serialize};
use std::{fs, io::{self, Read, Write}, path::{Path, PathBuf}, time::Duration};

#[derive(Clone)]
pub struct Store {
    pub root: PathBuf,
    pub keys: Vec<VerifyingKey>,
    pub system: String,
    /// No feed is older than the launcher that reads it. So a new computer cannot be given a feed from long ago either.
    pub since: u64,
}

#[derive(Clone, Default, Serialize, Deserialize)]
#[serde(default)]
struct State {
    current: Option<String>,
    previous: Option<String>,
    /// Newest feed seen, against an old one that somebody plays back.
    serial: u64,
    /// The build that was left with "Back to". It does not come again by itself.
    left: Option<String>,
    /// The highest build that was ever here. A lower one is not an update, whatever the feed says.
    newest: u32,
}

#[derive(Clone, Debug, PartialEq)]
pub struct Build { pub id: String, pub release: Release, pub folder: PathBuf }

pub fn id(release: &Release) -> String { format!("{:04}-{}", release.build, &release.hash[..8]) }

/// A file that is there completely or not at all, also after a power cut.
pub fn write_whole(path: &Path, data: &[u8]) -> Result<(), Trouble> {
    let temp = path.with_extension("new");
    let mut file = fs::File::create(&temp).map_err(|e| Trouble::at(&temp, e))?;
    file.write_all(data).and_then(|_| file.sync_all()).map_err(|e| Trouble::at(&temp, e))?;
    drop(file);
    patient(path, || fs::rename(&temp, path))
}

/// Nothing if there is no such file. One that is there and cannot be read is an error, so that nobody takes it for empty.
pub fn read_whole(path: &Path) -> Result<Option<Vec<u8>>, Trouble> {
    let mut data = None;
    patient(path, || match fs::read(path) { Ok(d) => { data = Some(d); Ok(()) } Err(e) if e.kind() == io::ErrorKind::NotFound => Ok(()), Err(e) => Err(e) })?;
    Ok(data)
}

/// Virus scanners open new files for a moment. That passes, so wait up to ten seconds.
pub fn patient(path: &Path, mut act: impl FnMut() -> io::Result<()>) -> Result<(), Trouble> {
    for turn in 0.. {
        match act() {
            Ok(()) => return Ok(()),
            Err(e) if cfg!(windows) && matches!(e.raw_os_error(), Some(5 | 32 | 33)) => {
                if turn == 40 { return Err(Trouble::new(Kind::Held, format!("{}: {e}", path.display()))); }
                std::thread::sleep(Duration::from_millis(250));
            }
            Err(e) => return Err(Trouble::at(path, e)),
        }
    }
    unreachable!()
}

impl Store {
    pub fn new(root: PathBuf, keys: Vec<VerifyingKey>, system: &str) -> Result<Store, Trouble> {
        fs::create_dir_all(&root).map_err(|e| Trouble::at(&root, e))?;
        Ok(Store { root: root.canonicalize().map(platform::plain).unwrap_or(root), keys, system: system.into(), since: if cfg!(feature = "sample") { 0 } else { crate::net::made().saturating_sub(86400) } })
    }
    pub fn builds(&self) -> PathBuf { self.root.join("builds") }
    fn state(&self) -> Result<State, Trouble> { Ok(read_whole(&self.root.join("state.json"))?.and_then(|d| serde_json::from_slice(&d).ok()).unwrap_or_default()) }
    fn keep(&self, state: &State) -> Result<(), Trouble> { write_whole(&self.root.join("state.json"), &serde_json::to_vec(state).unwrap()) }

    /// A finished build, with its signature checked again.
    fn build(&self, id: &str) -> Option<Build> {
        if !plain_name(id) { return None; }
        let folder = self.builds().join(id);
        let envelope: Envelope = serde_json::from_slice(&fs::read(self.builds().join(format!("{id}.json"))).ok()?).ok()?;
        let release = open(&envelope, &self.keys).ok()?.games.get(&self.system)?.clone();
        (self::id(&release) == id && folder.is_dir()).then(|| Build { id: id.into(), release, folder })
    }
    pub fn current(&self) -> Option<Build> { let s = self.state().ok()?; s.current.and_then(|id| self.build(&id)).or_else(|| s.previous.and_then(|id| self.build(&id))) }
    pub fn previous(&self) -> Option<Build> { let s = self.state().ok()?; let now = self.current()?; s.previous.filter(|id| *id != now.id).and_then(|id| self.build(&id)) }

    /// One streak across launcher restarts. A different build, clean exit or longer run breaks it.
    pub fn windows_ended(&self, build: &Build, elapsed: Duration, code: Option<i32>, cards: impl FnOnce() -> String) -> Option<Trouble> {
        let path = self.root.join("early-exits");
        let last = fs::read_to_string(&path).unwrap_or_default();
        let count = if matches!(code, None | Some(0)) || elapsed >= Duration::from_secs(120) {
            0
        } else {
            match last.split_once(' ') {
                Some((id, "1")) if id == build.id => 2,
                Some((id, "2" | "3")) if id == build.id => 3,
                _ => 1,
            }
        };
        let next = if count == 0 { String::new() } else { format!("{} {count}", build.id) };
        if last != next {
            if let Err(e) = write_whole(&path, next.as_bytes()) {
                crate::report::note(&self.root, &format!("Cannot remember early exits: {e:?}"));
            }
        }
        if count == 3 { Some(Trouble::graphics(build.release.build, cards())) }
        else { self.ended(build, elapsed, code == Some(0)) }
    }

    /// Keep trial results beside the signed lists so a game exit cannot overwrite a concurrent update to state.json.
    pub fn ended(&self, build: &Build, elapsed: Duration, success: bool) -> Option<Trouble> {
        let played = self.builds().join(format!("{}.played", build.id));
        let early = elapsed < Duration::from_secs(8);
        if played.is_file() {
            return (early && (cfg!(target_os = "macos") || !success)).then(|| Trouble::new(Kind::Closed, "closed early"));
        }
        // A long first session counts for future starts even if it ended with an error.
        if (success && !early) || elapsed >= Duration::from_secs(180) {
            if let Err(e) = fs::write(&played, []) {
                crate::report::note(&self.root, &format!("Cannot remember build {} ran: {e}", build.id));
            }
        }
        (early || !success).then(|| Trouble::new(Kind::TrialClosed(build.release.build), "closed on trial"))
    }

    pub fn list(&self, id: &str, release: &Release) -> Result<List, Trouble> {
        let path = self.builds().join(format!("{id}.list"));
        read_list(&fs::read(&path).map_err(|e| Trouble::new(Kind::Damaged, format!("{}: {e}", path.display())))?, release)
    }

    /// An older feed than the newest one seen, or than this launcher. Remembers a newer one.
    pub fn stale(&self, feed: &Feed) -> Result<bool, Trouble> {
        let mut state = self.state()?;
        if feed.serial > state.serial && feed.serial >= self.since { state.serial = feed.serial; self.keep(&state)?; }
        Ok(feed.serial < state.serial || feed.serial < self.since)
    }

    /// The build this feed offers, unless it is the one at hand, an older feed, or the one that was left on purpose.
    pub fn offer(&self, feed: &Feed, asked: bool) -> Result<Option<Release>, Trouble> {
        if self.stale(feed)? { return Ok(None); }
        let state = self.state()?;
        let Some(release) = feed.games.get(&self.system) else {
            return if self.current().is_some() { Ok(None) } else { Err(Trouble::new(Kind::NoGame, "no release for this system")) };
        };
        let id = id(release);
        if release.build < state.newest && self.current().is_some() { return Ok(None); }
        if self.current().is_some_and(|b| b.id == id) || !asked && state.left.as_ref() == Some(&id) { return Ok(None); }
        Ok(Some(release.clone()))
    }

    /// Makes a finished folder the played one. The order matters: folder, then paper, then state.
    pub fn commit(&self, release: &Release, envelope: &Envelope) -> Result<Build, Trouble> {
        let id = id(release);
        let before = self.state()?;
        let folder = self.builds().join(&id);
        let part = self.builds().join(format!("{id}.part"));
        write_whole(&self.builds().join(format!("{id}.json")), &serde_json::to_vec(envelope).unwrap())?;
        if part.is_dir() {
            if folder.exists() { patient(&folder, || fs::remove_dir_all(&folder))?; }
            patient(&folder, || fs::rename(&part, &folder))?;
        }
        let old = self.current().map(|b| b.id).filter(|old| *old != id);
        let state = State { current: Some(id.clone()), previous: old.or(before.previous.filter(|p| *p != id)), left: None, serial: before.serial, newest: before.newest.max(release.build) };
        self.keep(&state)?;
        self.sweep();
        self.build(&id).ok_or_else(|| Trouble::new(Kind::Damaged, "the new build cannot be read"))
    }

    pub fn go_back(&self) -> Result<Build, Trouble> {
        let (now, old) = (self.current(), self.previous().ok_or_else(|| Trouble::new(Kind::UnavailableBuild, "no earlier build"))?);
        // Back and Restore must both pass the Play check before changing either slot.
        self.ready(&old).map_err(|e| Trouble::new(Kind::UnavailableBuild, format!("{}: {}", old.id, e.detail)))?;
        let now = now.map(|b| b.id);
        self.keep(&State { current: Some(old.id.clone()), previous: now.clone(), left: now, ..self.state()? })?;
        Ok(old)
    }

    /// Deletes builds nobody can start any more. What is still held stays until next time.
    fn sweep(&self) {
        let Ok(state) = self.state() else { return };
        let keep = [state.current, state.previous];
        for entry in fs::read_dir(self.builds()).into_iter().flatten().flatten() {
            let name = entry.file_name().to_string_lossy().into_owned();
            if keep.iter().flatten().any(|id| name == *id || name == format!("{id}.json") || name == format!("{id}.list") || name == format!("{id}.played")) { continue; }
            let path = entry.path();
            // The game may still run from an old folder. Moving it first tells, without taking half of it away.
            if path.is_dir() {
                let away = self.builds().join(format!("{}.gone", name.trim_end_matches(".gone")));
                if path != away && fs::rename(&path, &away).is_err() { continue; }
                let _ = fs::remove_dir_all(&away);
            } else { let _ = fs::remove_file(&path); }
        }
    }

    /// Quick look before every start: every file is there with its size, and the program itself is unchanged.
    pub fn ready(&self, build: &Build) -> Result<PathBuf, Trouble> {
        let list = self.list(&build.id, &build.release)?;
        for item in &list.files {
            let path = build.folder.join(&item.path);
            let fine = match (&item.link, fs::symlink_metadata(&path)) {
                (Some(_), Ok(meta)) => meta.is_symlink(),
                (None, Ok(meta)) => meta.is_file() && meta.len() == list.size(item),
                _ => false,
            };
            if !fine { return Err(Trouble::new(Kind::Damaged, format!("{} is missing or has another size", item.path))); }
        }
        let program = list.files.iter().find(|f| f.path == build.release.run).unwrap();
        let path = build.folder.join(&program.path);
        if !same(&path, program, &list)? { return Err(Trouble::new(Kind::Damaged, format!("{} was changed", program.path))); }
        Ok(path)
    }
}

/// Reads a file piece by piece and compares every one.
pub fn same(path: &Path, item: &Item, list: &List) -> Result<bool, Trouble> {
    let mut file = match fs::File::open(path) { Ok(f) => f, Err(e) if e.kind() == io::ErrorKind::NotFound => return Ok(false), Err(e) => return Err(Trouble::at(path, e)) };
    let mut data = Vec::new();
    for &i in &item.pieces {
        let piece = &list.pieces[i as usize];
        data.resize(piece.bytes as usize, 0);
        if file.read_exact(&mut data).is_err() || mark(&data) != piece.hash { return Ok(false); }
    }
    Ok(file.read(&mut [0]).map_err(|e| Trouble::at(path, e))? == 0)
}

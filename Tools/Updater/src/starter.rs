//! Which launcher opens. The one behind the icon is the starter: it never changes and is never replaced. Newer launchers lie in
//! two places of their own, `launcher/a` and `launcher/b`, and the starter opens the best of them. A new one goes into the place
//! that is not in use and is on trial until it has shown its window and read the feed. If it does not get that far, the next
//! click opens the one before. The starter itself is a launcher too, so there is always one left.
//!
//! One that proved itself is still doubted at every opening, until it has looked at the whole feed, brought the next launcher
//! if there is one, and lived on for a moment. After two openings without that the starter stays once and brings the next one
//! itself. So no launcher, however broken, can keep the one after it away.
//!
//! `launcher/turn.json` is written only by whoever holds the lock, each time as one step.
use crate::{feed::{safe_path, Release}, platform::{self, Lock}, store::{self, patient, read_whole, write_whole}, trouble::{Kind, Trouble}};
use serde::{Deserialize, Serialize};
use std::{collections::BTreeMap, fs, path::{Path, PathBuf}, sync::Mutex, time::{Duration, Instant}};

const PLACES: [&str; 2] = ["a", "b"];
/// As often as this a launcher may show its window without ever reading the feed. One that shows nothing has only one try.
const TRIES: u32 = 3;
/// A launcher that was just closed still holds the lock for a moment, and one that was just opened is not there at once.
const MOMENT: Duration = Duration::from_secs(2);
/// A launcher on trial gives a sign every few seconds. After so long without one it hangs.
const SILENCE: Duration = Duration::from_secs(30);
/// One opening of a good launcher that came to nothing, and how much of that is enough to leave it out once. Without internet
/// an opening costs only 1: it says little about the launcher, but one that never gets through again must not stay for ever.
const MISS: u32 = 5;
const ENOUGH: u32 = 10;
/// The window and the thread behind it both write the turn.
static TURN: Mutex<()> = Mutex::new(());

#[derive(Clone, Copy, Debug, Default, PartialEq, Serialize, Deserialize)]
enum Stage { #[default] Waiting, Opened, Shown, /** Shown, and the line or the clock was to blame that no feed came. */ Offline }

#[derive(Clone, Debug, PartialEq, Serialize, Deserialize)]
struct Slot { place: String, id: String, number: u32, run: String, hash: String }

/// Older and newer launchers read this too, so a field may be missing.
#[derive(Clone, Debug, Default, Serialize, Deserialize)]
#[serde(default)]
struct Turn {
    good: Option<Slot>,
    trial: Option<Slot>,
    /// How far the last launcher came that was opened from here.
    stage: Stage,
    /// Failed tries of launchers that are not taken again after too many.
    fails: BTreeMap<String, u32>,
    /// Openings of the good one that came to nothing, see `MISS`.
    doubt: u32,
}

/// What a launcher that was just clicked has to do.
pub enum Choice { /** Be the launcher. */ Stay(Lock), /** Open this one, then end. The lock goes with this program. */ Open(PathBuf, Lock), /** There is one already. */ Front }

fn home(root: &Path) -> PathBuf { root.join("launcher") }
fn read(root: &Path) -> Result<Turn, Trouble> { Ok(read_whole(&home(root).join("turn.json"))?.and_then(|d| serde_json::from_slice(&d).ok()).unwrap_or_default()) }
fn keep(root: &Path, turn: &Turn) -> Result<(), Trouble> { step(); write_whole(&home(root).join("turn.json"), &serde_json::to_vec(turn).unwrap())?; step(); Ok(()) }
fn wrong(text: impl std::fmt::Display) -> Trouble { Trouble::new(Kind::Other, text) }

/// Tests let the power go off at every one of these places.
fn step() {
    #[cfg(feature = "sample")]
    {
        static COUNT: std::sync::atomic::AtomicU32 = std::sync::atomic::AtomicU32::new(0);
        let who = if std::env::args().any(|a| a == "--opened") { "opened" } else { "starter" };
        let now = format!("{who} {}", COUNT.fetch_add(1, std::sync::atomic::Ordering::Relaxed));
        if std::env::var("HELIOPAUSE_DIE").is_ok_and(|n| n == now) { std::process::abort(); }
    }
}

impl Slot {
    fn folder(&self, root: &Path) -> PathBuf { home(root).join(&self.place) }
    /// The program, or nothing if it is gone or changed: a virus scanner may have taken it away. An error if it cannot be read
    /// right now, which says nothing about it: a scanner may be looking at it.
    fn program(&self, root: &Path) -> Result<Option<PathBuf>, Trouble> {
        if !PLACES.contains(&self.place.as_str()) || !safe_path(&self.run) { return Ok(None); }
        let path = self.folder(root).join(&self.run);
        let end = Instant::now() + MOMENT;
        loop {
            match fs::read(&path) {
                Ok(data) => return Ok((crate::feed::hash(&data) == self.hash).then_some(path)),
                Err(e) if e.kind() == std::io::ErrorKind::NotFound => return Ok(None),
                Err(e) if Instant::now() > end => return Err(Trouble::at(&path, e)),
                Err(_) => std::thread::sleep(Duration::from_millis(100)),
            }
        }
    }
}

/// Called with the lock, or with nothing when another launcher holds it.
pub fn choose(root: &Path, number: u32, mut lock: Option<Lock>) -> Choice {
    let wait = |time: Duration, yes: &mut dyn FnMut() -> bool| { let end = Instant::now() + time; while !yes() && Instant::now() < end { std::thread::sleep(Duration::from_millis(100)); } };
    let mut again = || { if lock.is_none() { lock = platform::lock(root).unwrap_or(None); } lock.is_some() };
    wait(MOMENT, &mut again);
    let Ok(mut turn) = read(root) else { return lock.map_or(Choice::Front, Choice::Stay) };
    let find = |turn: &Turn| -> Vec<u32> {
        turn.trial.iter().chain(&turn.good).filter(|s| PLACES.contains(&s.place.as_str()))
            .flat_map(|s| platform::games(&s.folder(root))).filter(|&id| id != std::process::id()).collect()
    };
    let mut open = find(&turn);
    if turn.stage == Stage::Opened && quiet(root) < MOMENT { wait(MOMENT, &mut || { open = find(&turn); !open.is_empty() }); }
    // One that was opened and never proved itself: it still works on it, or it hangs, or it is gone.
    let proving = turn.stage != Stage::Waiting;
    if !open.is_empty() && proving && quiet(root) > SILENCE {
        for id in open { platform::kill(id); }
        turn.stage = Stage::Opened;
        wait(MOMENT, &mut again);
    } else if !open.is_empty() { return Choice::Front; }
    let Some(held) = lock.take() else { return Choice::Front };

    let opened = |turn: &mut Turn, slot: &Slot| {
        let Some(program) = slot.program(root)? else { return Ok(None) };
        turn.stage = Stage::Opened;
        beat(root);
        // What cannot be written down is not tried. Otherwise nobody would know next time.
        keep(root, turn).map(|_| Some(program))
    };
    if let Some(trial) = turn.trial.clone() {
        if turn.stage == Stage::Waiting {
            // Somebody clicked a newer one from the internet: then the trial has to wait.
            if trial.number <= number { return Choice::Stay(held); }
            match opened(&mut turn, &trial) {
                Ok(Some(program)) => return Choice::Open(program, held),
                Ok(None) => {}
                // Not its fault. It is tried with the next click.
                Err(_) => return Choice::Stay(held),
            }
        }
        fail(&mut turn);
        if keep(root, &turn).is_err() { return Choice::Stay(held); }
    }
    // One that proved itself long ago is left out once if it showed nothing the last time, or came to nothing twice.
    let before = std::mem::take(&mut turn.stage);
    let doubted = before == Stage::Opened || turn.doubt >= ENOUGH;
    if let Some(good) = turn.good.clone().filter(|g| g.number > number) {
        if doubted { turn.doubt = ENOUGH - MISS; } else {
            turn.doubt += MISS;
            if let Ok(Some(program)) = opened(&mut turn, &good) { return Choice::Open(program, held); }
            turn.doubt -= MISS;
            turn.stage = Stage::Waiting;
        }
    }
    if before != Stage::Waiting || doubted { let _ = keep(root, &turn); }
    Choice::Stay(held)
}

/// The trial is over. The one before opens now, and may bring this one again unless it had its tries.
fn fail(turn: &mut Turn) {
    let Some(trial) = turn.trial.take() else { return };
    *turn.fails.entry(trial.id).or_default() += match turn.stage { Stage::Opened => TRIES, Stage::Waiting | Stage::Shown => 1, Stage::Offline => 0 };
    turn.stage = Stage::Waiting;
}

/// The program that was chosen did not even start. If it was only `held` by another program it is chosen again next time.
pub fn failed(root: &Path, held: bool) {
    let Ok(mut turn) = read(root) else { return };
    if held {
        if turn.trial.is_none() { turn.doubt = turn.doubt.saturating_sub(MISS); }
        turn.stage = Stage::Waiting;
    } else if turn.trial.is_some() { fail(&mut turn); } else { turn.good = None; turn.stage = Stage::Waiting; }
    let _ = keep(root, &turn);
}

/// How long ago the last sign was. A clock that was set back counts as just now.
fn quiet(root: &Path) -> Duration { fs::metadata(home(root).join("alive")).and_then(|m| m.modified()).map_or(Duration::MAX, |t| t.elapsed().unwrap_or_default()) }
/// The window still answers. Said by the thread that draws it.
pub fn beat(root: &Path) { let _ = fs::write(home(root).join("alive"), "."); }

/// Said by a launcher that was opened by the starter, from the thread of its window.
pub fn shown(root: &Path, offline: bool) {
    let _one = TURN.lock().unwrap();
    let Ok(mut turn) = read(root) else { return };
    let stage = if offline { Stage::Offline } else { Stage::Shown };
    if turn.stage != Stage::Waiting && turn.stage != stage { turn.stage = stage; let _ = keep(root, &turn); }
}
/// The window is there and the feed was read: this one can bring the next one, so it is good.
pub fn proved(root: &Path) -> bool {
    let _one = TURN.lock().unwrap();
    let Ok(mut turn) = read(root) else { return false };
    if let Some(trial) = turn.trial.take() { turn.fails.remove(&trial.id); turn.good = Some(trial); turn.doubt = MISS; }
    turn.stage = Stage::Waiting;
    keep(root, &turn).is_ok()
}
/// Said some seconds after a whole look at the feed, or after one that failed because of the line: the window still answers.
pub fn calm(root: &Path, offline: bool) -> bool {
    // The other thread may be bringing a launcher. The window does not wait for it.
    let Ok(_one) = TURN.try_lock() else { return false };
    let Ok(mut turn) = read(root) else { return false };
    turn.doubt = if offline { turn.doubt.saturating_sub(MISS - 1) } else { 0 };
    keep(root, &turn).is_ok()
}

/// The highest number of a launcher that was brought here.
pub fn newest(root: &Path) -> u32 { read(root).map_or(u32::MAX, |t| t.good.iter().chain(&t.trial).map(|s| s.number).max().unwrap_or(0)) }
/// This version had its tries and is not taken again.
pub fn given_up(root: &Path, id: &str) -> bool { read(root).is_ok_and(|t| t.fails.get(id).is_some_and(|&n| n >= TRIES)) }
/// It was fetched, but it does not even say its number.
pub fn dud(root: &Path, id: &str) {
    let _one = TURN.lock().unwrap();
    if let Ok(mut turn) = read(root) { *turn.fails.entry(id.into()).or_default() += 1; let _ = keep(root, &turn); }
}

/// Nothing if this launcher may be fetched. `Ok(true)` if it is here already and opens next time.
pub fn waits(root: &Path, id: &str) -> Result<bool, Trouble> {
    // Only a proof from the window is worth waiting for. A rejected launcher stays rejected.
    let end = Instant::now() + Duration::from_secs(10);
    let turn = loop {
        let turn = read(root)?;
        if turn.fails.get(id).is_some_and(|&n| n >= TRIES) { return Err(wrong(format!("launcher {id} did not work on this computer"))); }
        if turn.stage == Stage::Waiting { break turn; }
        if Instant::now() >= end { return Err(wrong("this launcher has to prove itself first")); }
        std::thread::sleep(Duration::from_millis(100));
    };
    let here = |slot: &Option<Slot>| slot.as_ref().filter(|s| s.id == id).map_or(Ok(false), |s| s.program(root).map(|p| p.is_some()));
    // The starter was opened in its place, because it was in doubt. Bringing the same one again would change nothing.
    if here(&turn.good)? { return Err(wrong(format!("launcher {id} is here and gets another chance at the next start"))); }
    here(&turn.trial)
}

/// Puts a checked new launcher into the place that is free. It opens with the next click.
pub fn arm(root: &Path, release: &Release, folder: &Path) -> Result<(), Trouble> {
    let _one = TURN.lock().unwrap();
    let mut turn = read(root)?;
    let own = std::env::current_exe().map(|p| p.canonicalize().map(platform::plain).unwrap_or(p)).unwrap_or_default();
    let place = PLACES.into_iter().find(|p| turn.good.as_ref().is_none_or(|g| g.place != *p) && !own.starts_with(home(root).join(p))).ok_or_else(|| wrong("no free place for a launcher"))?;
    if turn.trial.take().is_some() { turn.stage = Stage::Waiting; keep(root, &turn)?; }
    let (target, gone) = (home(root).join(place), home(root).join(format!("{place}.gone")));
    step();
    if gone.exists() { patient(&gone, || fs::remove_dir_all(&gone))?; }
    step();
    if target.exists() { patient(&target, || fs::rename(&target, &gone))?; }
    step();
    patient(&target, || fs::rename(folder, &target))?;
    step();
    let slot = Slot { place: place.into(), id: store::id(release), number: release.build, run: release.run.clone(), hash: String::new() };
    let program = target.join(&slot.run);
    let hash = crate::feed::hash(&fs::read(&program).map_err(|e| Trouble::at(&program, e))?);
    turn.trial = Some(Slot { hash, ..slot });
    keep(root, &turn)?;
    let _ = fs::remove_dir_all(&gone);
    Ok(())
}

//! The one door between the launcher and everything that loads. Window and engine know nothing of what lies behind it.
//! See `Download`: start, verify, pause, resume, cancel, progress. What goes wrong comes back as a `Trouble`, in words.
use crate::{feed::Release, install, net::Net, store::patient, trouble::{Kind, Trouble}};
use std::{fs, path::Path, sync::{atomic::Ordering::Relaxed, Mutex}, time::Instant};

#[derive(Clone, Copy, Debug, Default, PartialEq, Eq)]
pub enum State { #[default] Idle, Looking, Loading, Paused, Finishing, Done, Cancelled, Failed }

/// Who asked for a pause. The work goes on when nobody does any more.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Why { Asked, Playing }

#[derive(Clone, Debug, Default)]
pub struct Status {
    pub state: State,
    /// Bytes: read again from the disk while `Looking`, loaded from the internet from then on.
    pub done: u64,
    pub total: u64,
    /// Bytes a second over the last seconds, while the state is `Loading`.
    pub speed: u64,
    /// While the state is `Looking` or `Loading`: the line is gone at the moment, and the download goes on by itself.
    /// While it is `Failed`: why.
    pub trouble: Option<Trouble>,
}

pub struct Download { net: Net, work: install::Progress, end: Mutex<(State, Option<Trouble>)>, pace: Mutex<Option<(Instant, u64, f64)>> }

impl Download {
    pub fn new(net: Net) -> Download { Download { net, work: Default::default(), end: Default::default(), pace: Default::default() } }

    /// Brings `folder` to exactly this release and returns when every byte is checked and lies on the disk. It blocks, so it
    /// belongs on a thread of its own, one at a time. Whatever is in the folder already is used, so this is also how it goes on
    /// after a break, a cancel or a crash. Other builds beside the folder are used as a source and never changed.
    pub fn start(&self, release: &Release, folder: &Path) -> Result<(), Trouble> {
        self.work.begin();
        *self.pace.lock().unwrap() = None;
        *self.end.lock().unwrap() = (State::Looking, None);
        let result = install::get_list(&self.net, release, &folder.with_extension("list"), &self.work)
            .and_then(|list| install::make(&self.net, &list, folder, folder.parent().unwrap(), &self.work));
        *self.end.lock().unwrap() = match &result {
            Ok(()) => (State::Done, None),
            Err(_) if self.work.stop.load(Relaxed) => (State::Cancelled, None),
            Err(trouble) => (State::Failed, Some(trouble.clone())),
        };
        result
    }

    /// Reads every byte of a finished folder and loads again what is not right.
    pub fn verify(&self, release: &Release, folder: &Path) -> Result<(), Trouble> { self.start(release, folder) }

    /// Throws a half finished build away, so that the next `start` begins from nothing. A finished one is left alone.
    pub fn forget(&self, folder: &Path) -> Result<(), Trouble> {
        if folder.extension().is_none_or(|e| e != "part") { return Ok(()); }
        let list = folder.with_extension("list");
        if folder.exists() { patient(folder, || fs::remove_dir_all(folder))?; }
        if list.exists() { patient(&list, || fs::remove_file(&list))?; }
        Ok(())
    }

    pub fn pause(&self, why: Why) { self.hold(why, true); }
    pub fn resume(&self, why: Why) { self.hold(why, false); }
    fn hold(&self, why: Why, yes: bool) { match why { Why::Asked => &self.work.asked, Why::Playing => &self.work.playing }.store(yes, Relaxed); }

    /// Ends `start` at the next piece, with an error of kind `Stopped`. What is loaded stays.
    pub fn cancel(&self) { self.work.stop.store(true, Relaxed); }

    /// Cheap. The window asks four times a second.
    pub fn progress(&self) -> Status {
        let (state, trouble) = self.end.lock().unwrap().clone();
        let work = &self.work;
        let (loaded, load) = (work.loaded.load(Relaxed), work.to_load.load(Relaxed));
        let (done, total) = if load > 0 { (loaded, load) } else { (work.looked.load(Relaxed), work.to_look.load(Relaxed)) };
        let state = match state {
            State::Looking if work.paused() => State::Paused,
            State::Looking if work.finishing.load(Relaxed) => State::Finishing,
            State::Looking if load > 0 => State::Loading,
            other => other,
        };
        let trouble = trouble.or_else(|| work.offline.lock().unwrap().clone().filter(|_| matches!(state, State::Looking | State::Loading)));
        let speed = if state == State::Loading { self.speed(done) } else { *self.pace.lock().unwrap() = None; 0 };
        Status { state, done, total, speed, trouble }
    }

    /// Smoothed over about five seconds. Measured only as often as somebody asks.
    fn speed(&self, done: u64) -> u64 {
        let mut pace = self.pace.lock().unwrap();
        let (at, before, rate) = *pace.get_or_insert((Instant::now(), done, 0.0));
        let passed = at.elapsed().as_secs_f64();
        if passed < 0.5 { return rate as u64; }
        let now = done.saturating_sub(before) as f64 / passed;
        let rate = if rate == 0.0 { now } else { rate + (now - rate) * (passed / 5.0).min(1.0) };
        *pace = Some((Instant::now(), done, rate));
        rate as u64
    }
}

pub(crate) fn stopped() -> Trouble { Trouble::new(Kind::Stopped, "cancelled") }

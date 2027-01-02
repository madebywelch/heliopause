//! What happens behind the window: one thread that brings builds, one that looks whether the game runs.
use crate::{download::{Download, State, Why}, feed::*, net::Net, platform, report, starter, store::{self, Store}, trouble::{Help, Kind, Trouble}, view::{Action, Deck, Phase}};
use std::{fs, sync::{atomic::{AtomicBool, Ordering::Relaxed}, mpsc::{channel, Receiver, Sender}, Arc, Mutex}, time::{Duration, Instant}};

#[derive(Clone, Copy, Debug, PartialEq)]
enum Job { Check, Install, StartOver, Repair, GoBack(Option<u32>), Remove }

pub struct Engine {
    account: Option<crate::account::Account>,
    pub deck: Mutex<Deck>,
    download: Download,
    /// Brings the next launcher.
    helper: Download,
    store: Store,
    net: Net,
    jobs: Sender<Job>,
    offered: Mutex<Option<(Envelope, Release)>>,
    wake: Box<dyn Fn() + Send + Sync>,
    restart: AtomicBool,
    /// A feed with our signature was read since the start.
    heard: AtomicBool,
    /// The whole feed was looked at, and the next launcher is here if there is one.
    whole: AtomicBool,
    /// Install was pressed once. After a break it goes on without another click.
    agreed: AtomicBool,
    pace: Mutex<Pace>,
    /// One look at the running programs at a time, so an old one never overwrites a newer one.
    watching: Mutex<()>,
}

/// A new launcher is small. When it takes longer than this the game comes first, and what is loaded of it waits for the next look.
const HELPER: Duration = Duration::from_secs(30);
/// So long a new launcher may think about its own number.
const NUMBER: Duration = Duration::from_secs(20);

/// Speed over the last ten seconds or so. No minutes are promised before three have passed.
#[derive(Default)]
struct Pace { begin: Option<Instant>, last: Option<(Instant, u64)>, rate: f64 }
impl Pace {
    fn left(&mut self, done: u64, total: u64) -> Option<u64> {
        let now = Instant::now();
        let begin = *self.begin.get_or_insert(now);
        let (at, before) = *self.last.get_or_insert((now, done));
        let passed = (now - at).as_secs_f64();
        if passed >= 1.0 {
            let rate = done.saturating_sub(before) as f64 / passed;
            self.rate = if self.rate == 0.0 { rate } else { self.rate + (rate - self.rate) * (passed / 10.0).min(1.0) };
            self.last = Some((now, done));
        }
        ((now - begin).as_secs() >= 3 && self.rate > 1000.0).then(|| (total.saturating_sub(done) as f64 / self.rate) as u64)
    }
}

impl Engine {
    pub fn start(store: Store, net: Net, leaving: bool, wake: impl Fn() + Send + Sync + 'static) -> Arc<Engine> {
        let (jobs, inbox) = channel();
        let engine = Arc::new(Engine {
            account: crate::account::Account::start(),
            deck: Mutex::new(Deck { leaving, ..Deck::default() }), download: Download::new(net.clone()), helper: Download::new(net.clone()), store, net, jobs, offered: Mutex::new(None),
            wake: Box::new(wake), restart: AtomicBool::new(false), heard: AtomicBool::new(false), whole: AtomicBool::new(false), agreed: AtomicBool::new(false), pace: Default::default(), watching: Default::default(),
        });
        engine.refresh();
        let (one, two) = (engine.clone(), engine.clone());
        std::thread::spawn(move || one.work(inbox));
        std::thread::spawn(move || loop { two.watch(); std::thread::sleep(Duration::from_millis(1000)); });
        if !leaving { let _ = engine.jobs.send(Job::Check); }
        engine
    }

    fn set(&self, change: impl FnOnce(&mut Deck)) { change(&mut self.deck.lock().unwrap()); (self.wake)(); }
    fn log(&self, text: impl std::fmt::Display) { report::note(&self.store.root, &text.to_string()); }

    fn refresh(&self) {
        let (now, old) = (self.store.current(), self.store.previous());
        self.set(|d| {
            d.installed = now.as_ref().map(|b| b.release.build);
            if matches!(d.trouble.as_ref().map(|t| t.kind), Some(Kind::Graphics(build)) if Some(build) != d.installed) {
                d.trouble = None;
            }
            d.previous = old.map(|b| b.release.build);
            if let Some(b) = now { d.notes = Some((b.release.build, b.release.notes)); }
        });
    }
    fn watch(&self) {
        let _one = self.watching.lock().unwrap();
        let seen = !platform::games(&self.store.builds()).is_empty();
        // The monitor and child.wait() can both observe the same exit.
        let mut deck = self.deck.lock().unwrap();
        // A look from just before our game opened does not see it yet.
        let running = seen || deck.launched && deck.running;
        if running { self.download.pause(Why::Playing); } else { self.download.resume(Why::Playing); }
        if deck.running == running { return; }
        deck.running = running;
        if running {
            deck.said = None;
            deck.trouble = None;
        } else if !deck.leaving {
            let _ = self.jobs.send(Job::Check);
        }
        drop(deck);
        (self.wake)();
    }

    /// Progress as the window shows it. Called while it draws.
    pub fn look(&self) -> Deck {
        let mut deck = self.deck.lock().unwrap().clone();
        if let Phase::Looking(_) = deck.phase {
            let now = self.download.progress();
            let share = (now.done as f64 / now.total.max(1) as f64) as f32;
            deck.phase = match now.state {
                State::Finishing => Phase::Finishing,
                State::Paused if deck.paused || deck.running => Phase::Paused { done: now.done, total: now.total },
                State::Loading => {
                    let left = self.pace.lock().unwrap().left(now.done, now.total).filter(|_| now.trouble.is_none());
                    Phase::Loading { done: now.done, total: now.total, speed: now.speed, left }
                }
                State::Looking => Phase::Looking(share),
                _ => deck.phase,
            };
            if deck.trouble.is_none() { deck.trouble = now.trouble; }
        }
        deck
    }

    pub fn view(&self, deck: &Deck) -> crate::view::View {
        let mut view = crate::view::View::of(deck);
        if !deck.leaving { view.account = self.account.as_ref().map(|a| a.display()); }
        view
    }

    pub fn focused(&self) {
        if let Some(account) = &self.account { account.focused(); }
    }

    pub fn act(self: &Arc<Self>, action: Action) {
        let send = |job| { let _ = self.jobs.send(job); };
        match action {
            Action::Install => { self.agreed.store(true, Relaxed); self.set(|d| { d.trouble = None; d.phase = Phase::Looking(0.0); }); send(Job::Install); }
            Action::Play => if self.reserve() { let me = self.clone(); std::thread::spawn(move || me.play()); },
            Action::Show => if let Some(&id) = platform::games(&self.store.builds()).first() {
                platform::show(id, self.store.current().map(|b| b.folder.join(b.release.run)).as_deref());
            },
            Action::GoBack => send(Job::GoBack(None)),
            Action::PlayPrevious(build) => send(Job::GoBack(Some(build))),
            Action::Remove => send(Job::Remove),
            Action::Pause => { self.download.pause(Why::Asked); self.set(|d| d.paused = true); }
            Action::GoOn => { self.download.resume(Why::Asked); *self.pace.lock().unwrap() = Pace::default(); self.set(|d| d.paused = false); }
            Action::StartOver => { self.download.cancel(); send(Job::StartOver); }
            Action::Report | Action::Help(Help::Report) => { let me = self.clone(); std::thread::spawn(move || me.report()); }
            Action::Help(Help::ShowGame) => self.act(Action::Show),
            Action::Help(Help::Repair) => { self.set(|d| { d.trouble = None; d.phase = Phase::Looking(0.0); }); send(Job::Repair); }
            Action::Help(Help::TryAgain) => { self.set(|d| { d.trouble = None; d.phase = Phase::Checking; }); send(Job::Check); }
            Action::Help(help @ (Help::SetClock | Help::MakeRoom | Help::LogIn)) => {
                match help { Help::SetClock => platform::set_clock(), Help::LogIn => platform::log_in(), _ => platform::make_room() }
                // The settings are open now. What helps next is another try.
                self.set(|d| if let Some(t) = &mut d.trouble { t.asked = true; });
            }
            Action::SignIn | Action::ChooseName | Action::SignOut => if let Some(account) = &self.account { account.act(action); },
            Action::Close => {}
        }
    }

    fn work(self: Arc<Self>, inbox: Receiver<Job>) {
        let mut last = Instant::now();
        // A virus scanner may have taken the icon away, or somebody opened a newer launcher from the internet to replace it.
        if self.store.current().is_some() && !self.deck.lock().unwrap().leaving { self.place(false); }
        loop {
            // A connection that was gone is tried again every ten seconds, without a word.
            // A launcher that stays open looks for a new build every five minutes.
            let job = match inbox.recv_timeout(Duration::from_secs(10)) {
                Ok(job) => job,
                Err(std::sync::mpsc::RecvTimeoutError::Timeout) => {
                    let deck = self.deck.lock().unwrap();
                    let due = deck.trouble.as_ref().map_or(last.elapsed() >= Duration::from_secs(5 * 60), |t| t.passes());
                    if deck.phase == Phase::Idle && !deck.launched && !deck.running && !deck.leaving && due { Job::Check } else { continue }
                }
                Err(_) => return,
            };
            last = Instant::now();
            let result = match job {
                Job::Check => self.check(),
                Job::Install => self.install(),
                Job::StartOver => self.start_over(),
                Job::Repair => self.repair(),
                Job::GoBack(play) => {
                    // A second click or a queued update can change which build is previous.
                    if let Some(target) = play {
                        if self.store.previous().is_none_or(|b| b.release.build != target) { continue; }
                    }
                    self.set(|d| d.phase = Phase::Returning);
                    self.go_back()
                }
                Job::Remove => { self.set(|d| { d.phase = Phase::Removing; d.trouble = None; }); self.remove() }
            };
            if let Err(t) = &result { self.log(format!("{job:?}: {:?} {}", t.kind, t.detail)); }
            let play = result.is_ok() && matches!(job, Job::GoBack(Some(_)));
            self.refresh();
            self.download.resume(Why::Asked);
            self.set(|d| {
                d.phase = Phase::Idle;
                d.paused = false;
                match result {
                    Ok(()) => if d.trouble.as_ref().is_some_and(|t| t.passes()) || job != Job::Check { d.trouble = None },
                    Err(t) if t.kind == Kind::Stopped => {}
                    // The look after a game that closed by itself must not take its button away.
                    Err(_) if job == Job::Check && d.trouble.as_ref().is_some_and(|t| !t.passes()) => {}
                    Err(t) => d.trouble = Some(t),
                }
            });
            if play { self.act(Action::Play); }
        }
    }

    fn check(&self) -> Result<(), Trouble> {
        if self.deck.lock().unwrap().trouble.is_none() { self.set(|d| d.phase = Phase::Checking); }
        let envelope = self.net.feed()?;
        let feed = open(&envelope, &self.store.keys)?;
        // An old feed that lies there again brings nothing, neither a game nor a launcher.
        if self.store.stale(&feed)? { return Err(Trouble::new(Kind::NoAnswer, format!("the feed {} is older than one before", feed.serial))); }
        if let Some(place) = &feed.place { self.net.go(place)?; }
        let own = crate::number();
        let next = feed.launchers.get(&self.store.system).filter(|r| r.build > own);
        if feed.format != 1 && feed.needs <= own { return Err(Trouble::unsigned("a feed of another format")); }
        if feed.needs > own && next.is_none_or(|r| r.build < feed.needs) {
            *self.offered.lock().unwrap() = None;
            self.set(|d| d.offered = None);
            return Err(Trouble::new(Kind::NoAnswer, format!("launcher {} is required but not offered for {}", feed.needs, self.store.system)));
        }
        let sees = platform::beside("fault").is_none_or(|f| f.trim() != "blind");
        if sees { self.heard.store(true, Relaxed); }
        let mut whole = sees;
        if let Some(new) = next {
            // A launcher that cannot be replaced today still brings the game, unless the feed needs the new one.
            match self.renew(new) {
                Ok(()) if feed.needs > own => { self.restart.store(true, Relaxed); (self.wake)(); return Ok(()); }
                Ok(()) => {}
                Err(t) if feed.needs > own => return Err(t),
                Err(t) => {
                    whole &= starter::given_up(&self.store.root, &store::id(new));
                    self.log(format!("launcher {}: {:?} {}", new.build, t.kind, t.detail));
                }
            }
        }
        if whole { self.whole.store(true, Relaxed); }
        match self.store.offer(&feed, false)? {
            None => { *self.offered.lock().unwrap() = None; self.set(|d| d.offered = None); Ok(()) }
            Some(release) => {
                let new = self.store.current().is_none();
                self.set(|d| { d.offered = Some((release.build, release.load)); if new { d.notes = Some((release.build, release.notes.clone())); } });
                *self.offered.lock().unwrap() = Some((envelope, release));
                if new && !self.agreed.load(Relaxed) { Ok(()) } else { self.install() }
            }
        }
    }

    fn install(&self) -> Result<(), Trouble> {
        // A queued click may outlive the offer. Drop the lock before check takes it again.
        let offered = self.offered.lock().unwrap().clone();
        let Some((envelope, release)) = offered else { return self.check() };
        let first = self.store.current().is_none();
        // Placed at the first click, not at the first look. Nobody has to do without the game because of an icon.
        let placed = !first || self.place(true);
        self.build(&envelope, &release)?;
        *self.offered.lock().unwrap() = None;
        self.log(format!("build {:04} is here", release.build));
        self.set(|d| {
            d.offered = None;
            d.said = (!placed).then(|| "Could not create a shortcut. Keep the file you opened.".into());
        });
        Ok(())
    }

    /// The launcher in its place with the icon that opens it.
    fn place(&self, first: bool) -> bool {
        let newer = starter::newest(&self.store.root) < crate::number();
        platform::place(&self.store.root, first, newer).map_err(|t| self.log(format!("Icon: {:?} {}", t.kind, t.detail))).is_ok()
    }

    /// Throws away what is there of the new build and loads it from the beginning.
    fn start_over(&self) -> Result<(), Trouble> {
        if let Some((_, release)) = self.offered.lock().unwrap().as_ref() { self.download.forget(&self.store.builds().join(format!("{}.part", store::id(release))))?; }
        self.install()
    }

    fn build(&self, envelope: &Envelope, release: &Release) -> Result<(), Trouble> {
        *self.pace.lock().unwrap() = Pace::default();
        self.set(|d| { d.phase = Phase::Looking(0.0); d.said = None; d.trouble = None; });
        let (id, builds) = (store::id(release), self.store.builds());
        let folder = builds.join(&id);
        // A finished folder that never became the played one is checked and used.
        let part = if folder.is_dir() { folder } else { builds.join(format!("{id}.part")) };
        self.download.start(release, &part)?;
        self.store.commit(release, envelope).map(|_| ())
    }

    fn repair(&self) -> Result<(), Trouble> {
        let Some(build) = self.store.current() else { return self.check() };
        *self.pace.lock().unwrap() = Pace::default();
        self.set(|d| d.phase = Phase::Looking(0.0));
        self.download.verify(&build.release, &build.folder)?;
        self.set(|d| d.said = Some("Repair complete.".into()));
        Ok(())
    }

    fn go_back(&self) -> Result<(), Trouble> {
        let build = self.store.go_back()?;
        self.log(format!("back to build {:04}", build.release.build));
        self.set(|d| d.said = Some(format!("Using build {:04} until the next update.", build.release.build)));
        Ok(())
    }

    fn remove(&self) -> Result<(), Trouble> {
        if !platform::games(&self.store.builds()).is_empty() { return Ok(()); }
        platform::remove(&self.store.root)?;
        self.set(|d| d.gone = true);
        Ok(())
    }

    /// Brings a new launcher and lets it say its number. It opens with the next click, on trial, see `starter`.
    fn renew(&self, release: &Release) -> Result<(), Trouble> {
        if platform::beside("fault").is_some_and(|f| f.trim() == "stuck") { return Err(Trouble::new(Kind::Other, "a launcher that cannot bring the next one")); }
        let home = self.store.root.join("launcher");
        let id = store::id(release);
        if starter::waits(&self.store.root, &id)? { return Ok(()); }
        let folder = home.join(format!("{id}.part"));
        fs::create_dir_all(&home).map_err(|e| Trouble::at(&home, e))?;
        let begin = Instant::now();
        let over = AtomicBool::new(false);
        std::thread::scope(|scope| {
            scope.spawn(|| { while !over.load(Relaxed) && begin.elapsed() < HELPER { std::thread::sleep(Duration::from_millis(50)); } self.helper.cancel(); });
            let result = self.helper.start(release, &folder);
            over.store(true, Relaxed);
            result
        }).map_err(|t| if t.kind == Kind::Stopped { Trouble::new(Kind::NoAnswer, "the new launcher does not come through") } else { t })?;
        let program = folder.join(&release.run);
        if number_of(&program).map_err(|e| Trouble::at(&program, e))? != Some(release.build) {
            starter::dud(&self.store.root, &id);
            return Err(Trouble::new(Kind::Other, "the new launcher does not start"));
        }
        starter::arm(&self.store.root, release, &folder)?;
        for entry in fs::read_dir(&home).into_iter().flatten().flatten() {
            let name = entry.file_name().to_string_lossy().into_owned();
            if name.ends_with(".list") { let _ = fs::remove_file(entry.path()); }
            if name.ends_with(".part") { let _ = fs::remove_dir_all(entry.path()); }
        }
        self.log(format!("launcher {} opens at the next start", release.build));
        Ok(())
    }

    /// The first click takes the start, whatever the download does. `play` gives it back when the start fails or the game ends.
    fn reserve(&self) -> bool {
        let mut deck = self.deck.lock().unwrap();
        if deck.launched || deck.running || deck.phase == Phase::Returning { return false; }
        deck.launched = true;
        deck.said = None;
        deck.trouble = None;
        true
    }

    /// Only after `reserve`.
    fn play(&self) {
        (self.wake)();
        let result = self.store.current().ok_or_else(|| Trouble::new(Kind::Damaged, "no build")).and_then(|build| {
            if !platform::games(&self.store.builds()).is_empty() { return Err(Trouble::new(Kind::Running, "")); }
            let program = self.store.ready(&build)?;
            // Spawn Unity directly so the trial sees its exit and only this child gets the reader.
            let mut command = std::process::Command::new(&program);
            #[cfg(windows)]
            command.current_dir(program.parent().unwrap());
            command.env_remove("HELIOPAUSE_GAME_CODE_STDIN");
            #[cfg(not(feature = "sample"))]
            command.env_remove("HELIOPAUSE_ACCOUNT_ISSUER");
            if self.account.is_some() {
                command.stdin(std::process::Stdio::piped()).env("HELIOPAUSE_GAME_CODE_STDIN", "1");
            }
            let mut child = command.spawn().map_err(|e| Trouble::at(&program, e))?;
            if let (Some(account), Some(pipe)) = (&self.account, child.stdin.take()) { account.handoff(pipe); }
            Ok((build, child))
        });
        match result {
            Err(t) => { self.log(format!("Play: {:?} {}", t.kind, t.detail)); self.set(|d| { d.launched = false; d.trouble = Some(t); }); }
            Ok((build, mut child)) => {
                let started = Instant::now();
                self.set(|d| { self.download.pause(Why::Playing); d.running = true; });
                let end = child.wait();
                let elapsed = started.elapsed();
                self.set(|d| d.launched = false);
                self.log(format!("build {:04} ended after {} s: {end:?}", build.release.build, elapsed.as_secs()));
                #[cfg(windows)]
                let trouble = self.store.windows_ended(&build, elapsed, end.ok().and_then(|e| e.code()), || platform::active_cards().join(", "));
                #[cfg(not(windows))]
                let trouble = self.store.ended(&build, elapsed, end.is_ok_and(|e| e.success()));
                for _ in 0..20 { self.watch(); if !self.deck.lock().unwrap().running { break; } std::thread::sleep(Duration::from_millis(100)); }
                if let Some(t) = trouble {
                    self.set(|d| if !d.running && d.installed == Some(build.release.build) { d.trouble = Some(t); });
                }
            }
        }
    }

    fn report(&self) {
        { let mut deck = self.deck.lock().unwrap(); if deck.reporting { return; } deck.reporting = true; }
        (self.wake)();
        let build = self.store.current().map(|b| b.release.build);
        let made = report::make(&self.store.root, &platform::desktop(), &platform::logs(), &platform::names(), &platform::facts(), build);
        self.set(|d| {
            d.reporting = false;
            match &made {
                Ok(_) => { d.trouble = None; d.said = Some("Report saved to your desktop. Send it to the person who gave you the game.".into()); }
                Err(t) => d.trouble = Some(t.clone()),
            }
        });
        if let Ok(path) = made { platform::reveal(&path); }
    }

    pub fn close(&self) { self.download.cancel(); self.helper.cancel(); }
    pub fn heard(&self) -> bool { self.heard.load(Relaxed) }
    pub fn whole(&self) -> bool { self.whole.load(Relaxed) }
    pub fn offline(&self) -> bool { self.deck.lock().unwrap().trouble.as_ref().is_some_and(Trouble::outside) }
    pub fn wants_restart(&self) -> bool { self.restart.load(Relaxed) }
    pub fn root(&self) -> &std::path::Path { &self.store.root }
}

/// The number a launcher says it has. One that says nothing for too long is ended.
fn number_of(program: &std::path::Path) -> std::io::Result<Option<u32>> {
    use std::{io::Read, process::{Command, Stdio}};
    let mut child = Command::new(program).arg("--number").stdin(Stdio::null()).stdout(Stdio::piped()).stderr(Stdio::null()).spawn()?;
    let begin = Instant::now();
    loop {
        if let Some(status) = child.try_wait()? {
            if !status.success() { return Ok(None); }
            break;
        }
        if begin.elapsed() > NUMBER { let _ = child.kill(); let _ = child.wait(); return Ok(None); }
        std::thread::sleep(Duration::from_millis(20));
    }
    let mut said = String::new();
    child.stdout.take().unwrap().take(100).read_to_string(&mut said)?;
    Ok(said.trim().parse().ok())
}

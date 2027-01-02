//! However often Play is clicked and whatever the update does meanwhile, one game opens.
//! The engine calls `wake` after a click took the start and before it looks at a file. The tests hold it there.
mod bench;
use bench::*;
use launcher::{engine::Engine, trouble::Kind, view::{Action, Phase, View}};
use std::{fs, path::PathBuf, sync::{atomic::Ordering::Relaxed, Arc, Barrier, Condvar, Mutex}, time::{Duration, Instant}};

fn soon(what: &str, mut yes: impl FnMut() -> bool) {
    let end = Instant::now() + Duration::from_secs(40);
    while !yes() { assert!(Instant::now() < end, "waited for: {what}"); std::thread::sleep(Duration::from_millis(5)); }
}

/// Keeps everybody who comes while it is closed, and counts them.
#[derive(Default)]
struct Gate { state: Mutex<(bool, u32)>, opened: Condvar }
impl Gate {
    fn close(&self) { *self.state.lock().unwrap() = (true, 0); }
    fn open(&self) { self.state.lock().unwrap().0 = false; self.opened.notify_all(); }
    fn held(&self) -> u32 { self.state.lock().unwrap().1 }
    fn pass(&self) {
        let mut state = self.state.lock().unwrap();
        if state.0 { state.1 += 1; }
        while state.0 { state = self.opened.wait(state).unwrap(); }
    }
}

struct Seat { _b: Bench, gate: Arc<Gate>, engine: Arc<Engine>, game: PathBuf }
impl Seat {
    /// Build 72 is here. `prepare` sets up the host before the launcher opens.
    fn new(name: &str, prepare: impl FnOnce(&Bench)) -> Seat {
        let b = Bench::new(name);
        // Opens the account pipe. Nobody is signed in, so nothing is asked there.
        std::env::set_var("HELIOPAUSE_ACCOUNT_ISSUER", format!("http://127.0.0.1:{}", b.port));
        b.publish(72, &files(0));
        b.go().unwrap();
        prepare(&b);
        let gate = Arc::new(Gate::default());
        let wake = gate.clone();
        let engine = Engine::start(b.store.clone(), b.net.clone(), false, move || wake.pass());
        let game = b.store.current().unwrap().folder.join("Game.exe");
        Seat { _b: b, gate, engine, game }
    }
    fn loading(name: &str) -> Seat {
        let s = Seat::new(name, |b| { b.publish(73, &files(20_000_000)); b.host.speed.store(4_000_000, Relaxed); });
        soon("the update", || matches!(s.engine.look().phase, Phase::Loading { done, .. } if done > 1_000_000));
        s
    }
    fn starts(&self) -> Vec<String> { fs::read_to_string(self.game.with_extension("starts")).unwrap_or_default().lines().map(Into::into).collect() }
    fn end(&self) { fs::write(self.game.with_extension("end"), "").unwrap(); soon("the end", || !self.engine.look().running && !self.engine.look().launched); }

    /// Holds one start before its game opens and clicks on from many hands.
    fn click_often(&self, during: impl Fn(Phase) -> bool) {
        self.gate.close();
        self.engine.act(Action::Play);
        soon("the held start", || self.gate.held() == 1);
        let together = Barrier::new(8);
        std::thread::scope(|scope| for _ in 0..8 { scope.spawn(|| { together.wait(); self.engine.act(Action::Play); }); });
        let deck = self.engine.look();
        assert!(during(deck.phase), "{:?}", deck.phase);
        assert!(deck.launched && !deck.running);
        assert_eq!(View::of(&deck).main, Some(("Starting".into(), Action::Play)));
        std::thread::sleep(Duration::from_millis(300));
        assert_eq!(self.gate.held(), 1, "a second click took a start");
        assert!(self.starts().is_empty());
        self.gate.open();
        soon("the game", || self.engine.look().running && !self.starts().is_empty());
        // Two looks of the monitor, and clicks on a game that is open.
        for _ in 0..25 { self.engine.act(Action::Play); assert!(self.engine.look().running); std::thread::sleep(Duration::from_millis(100)); }
        assert_eq!(self.starts(), ["pipe "], "one game with one account pipe");
        assert!(self.engine.look().trouble.is_none(), "{:?}", self.engine.look().trouble);
    }
}
impl Drop for Seat {
    // Also after a failed check no game and no thread stays behind.
    fn drop(&mut self) { self.gate.open(); let _ = fs::write(self.game.with_extension("end"), ""); self.engine.close(); }
}

fn files(more: usize) -> Files { vec![("Game.exe", fs::read(env!("CARGO_BIN_EXE_sample-game")).unwrap()), ("Game_Data/big.assets", noise(2, 100_000 + more))] }

#[test]
fn while_it_checks_for_updates() {
    let s = Seat::new("once-checking", |b| b.host.far.store(4000, Relaxed));
    soon("the check", || s.engine.look().phase == Phase::Checking);
    s.click_often(|phase| phase == Phase::Checking);
    s.end();
    fs::remove_file(s.game.with_extension("end")).unwrap();
    s.engine.act(Action::Play);
    soon("a fresh game", || s.starts().len() == 2);
    s.end();
}

#[test]
fn while_an_update_loads() {
    let s = Seat::loading("once-loading");
    s.click_often(|phase| matches!(phase, Phase::Loading { .. }));
    assert!(matches!(s.engine.look().phase, Phase::Paused { .. }), "the game has the line for itself");
    s.end();
    soon("the update after the game", || s.engine.look().installed == Some(73));
}

#[test]
fn a_pause_by_hand_outlasts_the_game() {
    let s = Seat::loading("once-paused");
    s.engine.act(Action::Pause);
    soon("the pause", || matches!(s.engine.look().phase, Phase::Paused { .. }));
    s.click_often(|phase| matches!(phase, Phase::Paused { .. }));
    s.end();
    std::thread::sleep(Duration::from_millis(2500));
    let deck = s.engine.look();
    assert!(deck.paused && deck.installed == Some(72) && matches!(deck.phase, Phase::Paused { .. }), "{:?}", deck.phase);
    s.engine.act(Action::GoOn);
    soon("the update", || s.engine.look().installed == Some(73));
}

#[test]
fn a_failed_start_can_be_tried_again() {
    let s = Seat::loading("once-failed");
    let away = s.game.with_extension("away");
    fs::rename(&s.game, &away).unwrap();
    s.engine.act(Action::Play);
    soon("what is wrong", || s.engine.look().trouble.is_some_and(|t| t.kind == Kind::Damaged));
    assert!(!s.engine.look().launched && s.starts().is_empty());
    fs::rename(&away, &s.game).unwrap();
    s.click_often(|phase| matches!(phase, Phase::Loading { .. }));
    s.end();
}

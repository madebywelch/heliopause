//! What the window says in every state. Pure: the same state always gives the same window.
use crate::trouble::{size, Help, Trouble};

pub const TITLE: &str = "Heliopause Launcher";

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Action {
    #[cfg(feature = "local-accounts")] SignIn,
    #[cfg(feature = "local-accounts")] SignOut,
    Install, Play, Show, Help(Help), Report, GoBack, PlayPrevious(u32), Pause, GoOn, StartOver, Remove, Close }

#[derive(Clone, Copy, Debug, PartialEq)]
pub enum Phase { Idle, Checking, Looking(f32), Loading { done: u64, total: u64, speed: u64, left: Option<u64> }, Paused { done: u64, total: u64 }, Finishing, Starting, Returning, Removing }

#[derive(Clone, Debug)]
pub struct Deck {
    pub installed: Option<u32>,
    pub previous: Option<u32>,
    /// Build and size of a first download.
    pub offered: Option<(u32, u64)>,
    pub notes: Option<(u32, Vec<String>)>,
    pub phase: Phase,
    pub trouble: Option<Trouble>,
    pub running: bool,
    /// Somebody clicked Pause.
    pub paused: bool,
    pub said: Option<String>,
    pub reporting: bool,
    /// Opened to take the game away.
    pub leaving: bool,
    pub gone: bool,
}
impl Default for Deck {
    fn default() -> Self {
        Deck { installed: None, previous: None, offered: None, notes: None, phase: Phase::Idle, trouble: None, running: false, paused: false,
            said: None, reporting: false, leaving: false, gone: false }
    }
}

#[derive(Clone, Debug, Default, PartialEq)]
pub struct View {
    #[cfg(feature = "local-accounts")]
    pub account: Option<(String, Option<Action>)>,
    pub heading: String,
    pub line: String,
    pub worry: bool,
    pub main: Option<(String, Action)>,
    pub second: Option<(String, Action)>,
    /// Progress in place of the large button, or small beside it.
    pub large: Option<f32>,
    pub small: Option<(f32, String)>,
    pub notes: Option<(String, Vec<String>)>,
    pub links: Vec<(String, Action)>,
}

fn minutes(left: Option<u64>) -> String {
    match left {
        None => String::new(),
        Some(s) if s < 60 => ", less than a minute left".into(),
        Some(s) if s < 90 => ", about one minute left".into(),
        Some(s) if s < 5400 => format!(", about {} minutes left", (s + 30) / 60),
        Some(s) => format!(", about {} hours left", (s + 1800) / 3600),
    }
}
fn thousands(n: u64) -> String { if n >= 1000 { format!("{},{:03}", n / 1000, n % 1000) } else { n.to_string() } }

/// An update is often only two megabytes, so small ones are told more exactly.
fn share(done: u64, total: u64) -> String {
    if total < 20_000_000 { format!("{:.1} of {:.1} MB", (done / 100_000) as f64 / 10.0, total.div_ceil(100_000) as f64 / 10.0) }
    else { format!("{} of {} MB", thousands(done / 1_000_000), thousands(total.div_ceil(1_000_000))) }
}

/// The work that goes on, as a share and as words.
fn work(phase: Phase) -> Option<(f32, String)> {
    match phase {
        Phase::Looking(f) => Some((f, "Checking files".into())),
        Phase::Loading { done, total, speed, left } => {
            let f = if total == 0 { 0.0 } else { (done as f64 / total as f64).min(1.0) as f32 };
            let speed = if speed < 50_000 { String::new() } else { format!(", {:.1} MB/s", speed as f64 / 1e6) };
            Some((f, format!("{}{speed}{}", share(done, total), minutes(left))))
        }
        Phase::Paused { done, total } => {
            let f = (done as f64 / total.max(1) as f64).min(1.0) as f32;
            Some((f, format!("Paused at {}", share(done, total))))
        }
        Phase::Finishing => Some((1.0, "Last checks".into())),
        _ => None,
    }
}

impl View {
    pub fn of(deck: &Deck) -> View {
        let mut view = View { notes: deck.notes.as_ref().map(|(b, lines)| (format!("Build {b:04}"), lines.clone())), ..View::default() };
        if deck.leaving { return view.leave(deck); }
        let wrong = deck.trouble.as_ref();
        match (deck.installed, deck.running) {
            (_, true) => {
                view.heading = "Heliopause is open".into();
                if work(deck.phase).is_some() { view.line = "Update resumes when you close the game.".into(); }
                view.main = Some(("Show the game".into(), Action::Show));
            }
            (Some(_), _) => {
                view.heading = "Ready to play".into();
                view.main = Some((if deck.phase == Phase::Starting { "Starting" } else { "Play" }.into(), Action::Play));
                view.small = work(deck.phase).map(|(f, text)| (f, match deck.phase {
                    Phase::Looking(_) => format!("{text} {}%", (f * 100.0) as u32),
                    Phase::Loading { .. } => format!("Update {}%, {text}", (f * 100.0) as u32),
                    _ => text,
                }));
                if deck.phase == Phase::Checking { view.line = "Checking for updates".into(); }
                if deck.phase == Phase::Returning { view.heading = "Switching builds".into(); }
            }
            (None, _) => {
                view.heading = "Heliopause".into();
                if let Some((f, text)) = work(deck.phase) {
                    view.heading = "Installing Heliopause".into();
                    view.large = Some(f);
                    view.line = text;
                } else if let Some((_, load)) = deck.offered.filter(|_| wrong.is_none() && deck.phase == Phase::Idle) {
                    view.line = format!("{} download", size(load));
                    view.main = Some(("Install".into(), Action::Install));
                } else if wrong.is_none() { view.heading = "Checking for updates".into(); }
            }
        }
        let report = |label: &str| (if deck.reporting { "Preparing report" } else { label }.into(), Action::Report);
        let mut report_label = "Make a report";
        if let Some(trouble) = wrong {
            let (help, label) = trouble.help();
            view.line = trouble.sentence(deck.installed.is_some());
            view.worry = true;
            if matches!(trouble.kind, crate::trouble::Kind::Graphics(_)) {
                view.heading = "The game closed three times".into();
                report_label = label;
                if view.small.is_none() {
                    view.second = Some(report(label));
                    return view;
                }
            }
            if help == Help::Repair { view.heading = "Repair needed".into(); }
            let text = if help == Help::Report { report(label).0 } else { label.into() };
            let button = Some((text, Action::Help(help)));
            // A damaged or blocked game cannot be played, so there the help is the large button.
            if view.main.is_none() && view.large.is_none() || matches!(help, Help::Repair) && view.small.is_none() { view.main = button; }
            else if view.large.is_none() && view.small.is_none() { view.second = button; }
        } else if let Some(said) = &deck.said { view.line = said.clone(); }
        if let (Some(now), Some(old), false, Phase::Idle) = (deck.installed, deck.previous, deck.running, deck.phase) {
            if old < now && wrong.is_some_and(|t| t.kind == crate::trouble::Kind::TrialClosed(now)) {
                view.heading = "Try the previous build".into();
                view.main = Some((format!("Play build {old:04}"), Action::PlayPrevious(old)));
                view.links.push((format!("Try build {now:04} again"), Action::Play));
                return view;
            }
            view.links.push((if old < now { format!("Back to build {old:04}") } else { format!("Restore build {old:04}") }, Action::GoBack));
        }
        match deck.phase {
            _ if deck.running => {}
            Phase::Paused { .. } => { view.links.push(("Resume".into(), Action::GoOn)); view.links.push(("Start over".into(), Action::StartOver)); }
            Phase::Loading { .. } => view.links.push(("Pause".into(), Action::Pause)),
            _ => {}
        }
        if !view.main.iter().chain(&view.second).any(|(_, action)| *action == Action::Help(Help::Report)) {
            view.links.push(report(report_label));
        }
        view
    }

    fn leave(mut self, deck: &Deck) -> View {
        self.notes = None;
        if deck.gone {
            self.heading = "Heliopause removed".into();
            self.line = "Your saved games are safe.".into();
            self.main = Some(("Close".into(), Action::Close));
        } else {
            self.heading = "Remove Heliopause?".into();
            self.line = if let Some(t) = &deck.trouble { t.sentence(false) }
                else if deck.running { "Close the game first.".into() }
                else { "The launcher will also be removed. Your saved games stay.".into() };
            self.worry = deck.trouble.is_some() || deck.running;
            self.main = Some(("Keep".into(), Action::Close));
            self.second = Some((if deck.phase == Phase::Removing { "Removing" } else { "Remove" }.into(), Action::Remove));
        }
        self
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::trouble::Kind;
    #[test]
    fn play_is_always_there() {
        for phase in [Phase::Idle, Phase::Checking, Phase::Looking(0.2), Phase::Loading { done: 1, total: 9, speed: 0, left: None }, Phase::Finishing] {
            for trouble in [None, Some(Kind::Offline), Some(Kind::DiskFull), Some(Kind::Unsigned), Some(Kind::Held), Some(Kind::Clock)] {
                let view = View::of(&Deck { installed: Some(73), phase, trouble: trouble.map(|k| Trouble::new(k, "")), ..Deck::default() });
                assert_eq!(view.main.unwrap().1, Action::Play);
            }
        }
    }
    #[test]
    fn progress_is_honest() {
        let words = |done, total, speed, left| work(Phase::Loading { done, total, speed, left }).unwrap();
        assert_eq!(words(812_400_000, 1_959_300_000, 3_140_000, Some(370)).1, "812 of 1,960 MB, 3.1 MB/s, about 6 minutes left");
        assert_eq!(words(5, 0, 0, None).0, 0.0);
        assert_eq!(words(1_250_000, 1_960_000, 0, None).1, "1.2 of 2.0 MB");
        assert!(words(1, 10, 0, Some(20)).1.ends_with("less than a minute left"));
    }
}

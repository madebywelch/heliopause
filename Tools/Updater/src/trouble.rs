//! Everything that can go wrong, each with one plain sentence and one button that helps.
use std::{fmt::Display, io};

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Kind { Offline, NoAnswer, Login, Gone, Clock, DiskFull, Held, NoWrite, Damaged, Spoiled, Unsigned, Running, Blocked, Refused, Closed, TrialClosed(u32), Graphics(u32), NoGame, Stopped, Other }

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Help { TryAgain, LogIn, SetClock, MakeRoom, Repair, ShowGame, Report }

#[derive(Clone, Debug)]
pub struct Trouble {
    pub kind: Kind,
    /// Bytes that are missing on the disk.
    pub missing: u64,
    /// Seconds the other side asked us to wait before the next try.
    pub wait: u64,
    /// The settings that help were opened. What helps now is another try.
    pub asked: bool,
    pub card: String,
    /// For the launcher's own log, never for the window.
    pub detail: String,
}

impl Trouble {
    pub fn new(kind: Kind, detail: impl Display) -> Self { Trouble { kind, missing: 0, wait: 0, asked: false, card: String::new(), detail: detail.to_string() } }
    pub fn graphics(build: u32, card: String) -> Self {
        Self { card, ..Self::new(Kind::Graphics(build), "three short runs ended with errors") }
    }
    pub fn unsigned(detail: impl Display) -> Self { Self::new(Kind::Unsigned, detail) }
    pub fn spoiled(detail: impl Display) -> Self { Self::new(Kind::Spoiled, detail) }
    pub fn room(missing: u64) -> Self { Trouble { kind: Kind::DiskFull, missing, wait: 0, asked: false, card: String::new(), detail: format!("{missing} bytes missing") } }

    pub fn at(path: &std::path::Path, error: io::Error) -> Self {
        let mut trouble = Self::from(error);
        trouble.detail = format!("{}: {}", path.display(), trouble.detail);
        trouble
    }

    pub fn sentence(&self, installed: bool) -> String {
        let play = if installed { " You can still play." } else { "" };
        match self.kind {
            Kind::Offline => format!("There is no internet connection right now.{play}"),
            Kind::NoAnswer => format!("The place where the game lies does not answer right now.{play}"),
            Kind::Login => format!("This network does not let the launcher through. It may want you to log in first.{play}"),
            Kind::Gone => format!("This build made room for a newer one. The launcher looks for it now.{play}"),
            Kind::Clock => format!("The date or time of this computer is wrong, so no safe connection is possible.{play}"),
            Kind::DiskFull if self.missing > 0 => format!("There is not enough room on the disk. {} more is needed.{play}", size(self.missing)),
            Kind::DiskFull => format!("There is not enough room on the disk.{play}"),
            Kind::Held => format!("Another program, often the virus scanner, is holding a file of the game.{play}"),
            Kind::NoWrite => format!("The computer does not let the launcher write to its own folder.{play}"),
            Kind::Damaged => "Some files of the game are damaged.".into(),
            Kind::Spoiled => format!("Part of the download arrived damaged and was thrown away.{play}"),
            Kind::Unsigned => format!("The update does not carry our signature, so it was not used.{play}"),
            Kind::Running => "Heliopause is already open.".into(),
            Kind::Blocked => "The virus scanner of this computer blocked the game.".into(),
            Kind::Refused => "Windows does not let the game start, because it does not know it yet.".into(),
            Kind::TrialClosed(build) => format!("Build {build:04} closed."),
            Kind::Graphics(_) => {
                let card = if self.card.is_empty() { "your graphics card" } else { &self.card };
                format!("The graphics driver is the likely cause. Update the driver for {card}, then restart your PC.")
            }
            Kind::Closed => "The game closed right after it started.".into(),
            Kind::NoGame => "There is no game for this kind of computer yet.".into(),
            Kind::Stopped => format!("The download was stopped.{play}"),
            Kind::Other => format!("Something went wrong.{play}"),
        }
    }

    pub fn help(&self) -> (Help, &'static str) {
        match self.kind {
            _ if self.asked => (Help::TryAgain, "Try again"),
            Kind::Login => (Help::LogIn, "Open a web page"),
            Kind::Clock => (Help::SetClock, "Set the clock"),
            Kind::DiskFull => (Help::MakeRoom, "Make room"),
            Kind::Damaged | Kind::Blocked => (Help::Repair, "Repair"),
            Kind::Running => (Help::ShowGame, "Show the game"),
            Kind::Graphics(_) => (Help::Report, "Report a problem"),
            Kind::Closed | Kind::TrialClosed(_) | Kind::Refused => (Help::Report, "Make a report"),
            _ => (Help::TryAgain, "Try again"),
        }
    }

    /// The line or the clock of the computer is to blame, not the launcher that says so.
    pub fn outside(&self) -> bool { self.passes() || self.kind == Kind::Clock }
    /// Worth another try without asking anybody.
    pub fn passes(&self) -> bool { matches!(self.kind, Kind::Offline | Kind::NoAnswer | Kind::Login | Kind::Gone) }
}

impl From<io::Error> for Trouble {
    fn from(error: io::Error) -> Self {
        let code = error.raw_os_error().unwrap_or(0);
        // What comes through COM carries the same number inside a longer one.
        let code = if code as u32 >> 16 == 0x8007 { code & 0xffff } else { code };
        let kind = if cfg!(windows) {
            match code {
                112 | 39 => Kind::DiskFull,
                32 | 33 | 1224 | 303 => Kind::Held,
                5 | 19 => Kind::NoWrite,
                225 | 226 => Kind::Blocked,
                // Smart App Control, or a rule of a company.
                4551 | 1260 => Kind::Refused,
                _ => Kind::Other,
            }
        } else {
            match code { 28 | 69 => Kind::DiskFull, 1 | 13 | 30 => Kind::NoWrite, 16 | 26 => Kind::Held, _ => Kind::Other }
        };
        Trouble::new(kind, error)
    }
}

pub fn size(bytes: u64) -> String {
    let mb = bytes as f64 / 1e6;
    if mb >= 1000.0 { format!("{:.1} GB", mb / 1000.0) } else { format!("{:.0} MB", mb.ceil().max(1.0)) }
}

#[cfg(test)]
mod tests {
    use super::*;
    #[cfg(windows)]
    #[test]
    fn a_number_from_com_is_understood() { assert_eq!(Trouble::from(io::Error::from_raw_os_error(0x8007_0005u32 as i32)).kind, Kind::NoWrite); }
    #[test]
    fn every_trouble_has_a_sentence_and_a_button() {
        for kind in [Kind::Offline, Kind::NoAnswer, Kind::Login, Kind::Gone, Kind::Clock, Kind::DiskFull, Kind::Held, Kind::NoWrite, Kind::Damaged, Kind::Spoiled,
            Kind::Unsigned, Kind::Running, Kind::Blocked, Kind::Refused, Kind::Closed, Kind::NoGame, Kind::Stopped, Kind::Other] {
            let trouble = Trouble::new(kind, "x");
            assert!(trouble.sentence(true).ends_with('.') && trouble.sentence(true).len() < 130 && !trouble.help().1.is_empty());
            assert!(!trouble.sentence(false).contains("still play"));
        }
        assert!(Trouble::room(2_340_000_000).sentence(false).contains("2.3 GB more is needed"));
    }
}

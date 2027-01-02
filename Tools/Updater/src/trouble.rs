//! Everything that can go wrong, each with one plain sentence and one button that helps.
use std::{fmt::Display, io};

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Kind { Offline, NoAnswer, Login, Gone, Clock, DiskFull, Held, NoWrite, Damaged, UnavailableBuild, Spoiled, Unsigned, Running, Blocked, Refused, Closed, TrialClosed(u32), Graphics(u32), NoGame, Stopped, Other }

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
            Kind::Offline => format!("No internet connection.{play}"),
            Kind::NoAnswer => format!("The download server is not responding.{play}"),
            Kind::Login => format!("This network may require sign-in.{play}"),
            Kind::Gone => format!("Build unavailable. Checking for updates.{play}"),
            Kind::Clock => format!("Incorrect date or time prevents a secure connection.{play}"),
            Kind::DiskFull if self.missing > 0 => format!("Free up another {} on disk.{play}", size(self.missing)),
            Kind::DiskFull => format!("Not enough disk space.{play}"),
            Kind::Held => format!("Another program, possibly your antivirus, is using a game file.{play}"),
            Kind::NoWrite => format!("The launcher cannot write to its folder.{play}"),
            Kind::Damaged => "Some game files are damaged.".into(),
            Kind::UnavailableBuild => format!("That build is unavailable.{play}"),
            Kind::Spoiled => format!("Part of the download was damaged and discarded.{play}"),
            Kind::Unsigned => format!("Update rejected. Signature could not be verified.{play}"),
            Kind::Running => "Heliopause is already open.".into(),
            Kind::Blocked => "Your antivirus blocked the game.".into(),
            Kind::Refused => "Windows blocked the game because it is unrecognized.".into(),
            Kind::TrialClosed(build) => format!("Build {build:04} closed."),
            Kind::Graphics(_) => {
                let card = if self.card.is_empty() { "your graphics card" } else { &self.card };
                format!("Try updating the driver for {card}, then restart your PC.")
            }
            Kind::Closed => "The game closed on startup.".into(),
            Kind::NoGame => "Heliopause is not yet available for this computer.".into(),
            Kind::Stopped => format!("Download stopped.{play}"),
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
        for kind in [Kind::Offline, Kind::NoAnswer, Kind::Login, Kind::Gone, Kind::Clock, Kind::DiskFull, Kind::Held, Kind::NoWrite, Kind::Damaged, Kind::UnavailableBuild, Kind::Spoiled,
            Kind::Unsigned, Kind::Running, Kind::Blocked, Kind::Refused, Kind::Closed, Kind::NoGame, Kind::Stopped, Kind::Other] {
            let trouble = Trouble::new(kind, "x");
            assert!(trouble.sentence(true).ends_with('.') && trouble.sentence(true).len() < 130 && !trouble.help().1.is_empty());
            assert!(!trouble.sentence(false).contains("still play"));
        }
        assert!(Trouble::room(2_340_000_000).sentence(false).contains("Free up another 2.3 GB on disk"));
    }
}

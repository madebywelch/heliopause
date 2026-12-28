//! What differs between Windows and Mac. Both files offer the same functions.
#[cfg(windows)] mod windows;
#[cfg(windows)] pub use self::windows::*;
#[cfg(not(windows))] mod mac;
#[cfg(not(windows))] pub use self::mac::*;

use std::path::PathBuf;

/// The folder of a test, only in builds made for tests.
pub fn sandbox() -> Option<PathBuf> {
    if cfg!(feature = "sample") { std::env::var_os("HELIOPAUSE_HOME").map(PathBuf::from) } else { None }
}
/// A file next to the program with a word for a test, only in builds made for tests.
pub fn beside(name: &str) -> Option<String> {
    if cfg!(feature = "sample") { std::fs::read_to_string(std::env::current_exe().ok()?.with_extension(name)).ok() } else { None }
}
/// Addresses and keys, fixed when the launcher was built.
pub fn origin() -> (String, String) {
    let from = |name: &str, fixed: Option<&str>| {
        (if cfg!(feature = "sample") { std::env::var(name).ok() } else { None }).or(fixed.map(Into::into)).unwrap_or_default()
    };
    (from("HELIOPAUSE_FEED", option_env!("FEED_URL")), from("HELIOPAUSE_KEY", option_env!("PUBLIC_KEY")))
}

/// Unity starts a watcher beside the game. It may outlive it for a moment and is not the game.
pub fn is_game(path: &std::path::Path) -> bool { !path.file_name().is_some_and(|n| n.to_string_lossy().to_lowercase().contains("crashhandler")) }

/// The starter behind the icon can be newer than both update slots. Read its
/// build stamp without running it, even if this download is an old copy.
fn may_replace(own: &std::path::Path, target: &std::path::Path) -> Result<bool, crate::trouble::Trouble> {
    let read = |path: &std::path::Path| std::fs::read(path).map_err(|e| crate::trouble::Trouble::at(path, e));
    let data = read(target)?;
    if data == read(own)? { return Ok(false); }
    #[cfg(feature = "sample")]
    if let Some(n) = std::fs::read_to_string(target.with_extension("number")).ok().and_then(|s| s.trim().parse::<u32>().ok()) {
        return Ok(n <= crate::number());
    }
    Ok(installed_number(&data).is_none_or(|n| n <= crate::number()))
}

fn installed_number(data: &[u8]) -> Option<u32> {
    let prefix = b"HELIOPAUSE LAUNCHER ";
    data.windows(prefix.len()).enumerate().find_map(|(at, bytes)| {
        if bytes != prefix { return None; }
        let rest = &data[at + prefix.len()..];
        let end = rest.iter().take(11).position(|&v| v == b' ')?;
        if !rest[end..].starts_with(b" REAL;") { return None; }
        std::str::from_utf8(&rest[..end]).ok()?.parse().ok()
    })
}

#[test]
fn starter_stamp_survives_other_text_in_the_program() {
    assert_eq!(installed_number(b"HELIOPAUSE LAUNCHER \0HELIOPAUSE LAUNCHER 121 REAL;"), Some(121));
    assert_eq!(installed_number(b"HELIOPAUSE LAUNCHER 120"), None);
}

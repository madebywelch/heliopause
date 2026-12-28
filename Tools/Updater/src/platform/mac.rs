use crate::trouble::{Kind, Trouble};
use std::{ffi::CString, fs, io, os::unix::{ffi::{OsStrExt, OsStringExt}, fs::PermissionsExt}, path::{Path, PathBuf}, process::{Child, Command}};

const BUNDLE: &str = "Heliopause Launcher.app";

pub fn plain(path: PathBuf) -> PathBuf { path }
fn home() -> PathBuf { std::env::var_os("HOME").map(PathBuf::from).unwrap_or_else(|| "/".into()) }
pub fn root() -> PathBuf { super::sandbox().unwrap_or_else(|| home().join("Library/Application Support/HeliopauseLauncher")) }
pub fn desktop() -> PathBuf { super::sandbox().unwrap_or_else(home).join("Desktop") }
fn applications() -> PathBuf { super::sandbox().unwrap_or_else(home).join("Applications") }

pub fn free(path: &Path) -> u64 {
    let Ok(path) = CString::new(path.as_os_str().as_bytes()) else { return u64::MAX };
    unsafe { let mut s: libc::statvfs = std::mem::zeroed(); if libc::statvfs(path.as_ptr(), &mut s) == 0 { s.f_bavail as u64 * s.f_frsize as u64 } else { u64::MAX } }
}
pub fn link(target: &str, path: &Path) -> Result<(), Trouble> {
    if fs::read_link(path).is_ok_and(|t| t == Path::new(target)) { return Ok(()); }
    if fs::symlink_metadata(path).is_ok() { fs::remove_file(path).map_err(|e| Trouble::at(path, e))?; }
    std::os::unix::fs::symlink(target, path).map_err(|e| Trouble::at(path, e))
}
/// APFS copies without using room. Says whether bytes were written that still have to reach the disk.
pub fn take(from: &Path, to: &Path) -> io::Result<bool> { fs::copy(from, to).map(|_| false) }
/// What a file really occupies. One that was only given its length holds no room yet.
pub fn held(meta: &fs::Metadata) -> u64 { std::os::unix::fs::MetadataExt::blocks(meta) * 512 }
pub fn program(path: &Path, yes: bool) -> Result<(), Trouble> {
    fs::set_permissions(path, fs::Permissions::from_mode(if yes { 0o755 } else { 0o644 })).map_err(|e| Trouble::at(path, e))
}

/// Every running program from this folder.
pub fn games(builds: &Path) -> Vec<u32> {
    let mut ids = vec![0i32; 8192];
    let n = unsafe { libc::proc_listallpids(ids.as_mut_ptr().cast(), (ids.len() * 4) as i32) };
    ids.truncate(n.max(0) as usize);
    ids.into_iter().filter(|&id| program_of(id).is_some_and(|path| path.starts_with(builds) && super::is_game(&path))).map(|id| id as u32).collect()
}
fn program_of(id: i32) -> Option<PathBuf> {
    let mut text = vec![0u8; 4096];
    let n = unsafe { libc::proc_pidpath(id, text.as_mut_ptr().cast(), 4096) };
    text.truncate(n.max(0) as usize);
    (n > 0).then(|| PathBuf::from(std::ffi::OsString::from_vec(text)))
}
fn bundle(program: &Path) -> Option<&Path> { program.ancestors().find(|p| p.extension().is_some_and(|e| e == "app")) }

/// `open -W` lives as long as the game. A window of 1280 x 800, as the launcher before this one asked for.
pub fn start(program: &Path) -> io::Result<Child> {
    match bundle(program) {
        Some(app) => Command::new("/usr/bin/open").arg("-W").arg("-n").arg(app)
            .args(["--args", "-screen-fullscreen", "0", "-screen-width", "1280", "-screen-height", "800"]).spawn(),
        None => Command::new(program).spawn(),
    }
}
pub fn show(_id: u32, program: Option<&Path>) { if let Some(app) = program.and_then(bundle) { open(app); } }
fn open(what: impl AsRef<std::ffi::OsStr>) { let _ = Command::new("/usr/bin/open").arg(what).status(); }
pub fn reveal(path: &Path) { let _ = Command::new("/usr/bin/open").arg("-R").arg(path).status(); }
pub fn set_clock() { open("x-apple.systempreferences:com.apple.Date-Time-Settings.extension"); }
/// The page a Mac asks for itself to find out whether a network wants a login. Over http, so that the network can answer.
pub fn log_in() { open("http://captive.apple.com"); }
pub fn make_room() { open("x-apple.systempreferences:com.apple.settings.Storage"); }

pub struct Lock(#[allow(dead_code)] fs::File);
/// Nothing if another launcher has it. An error if nobody can have it. Whoever has it writes down who he is.
pub fn lock(root: &Path) -> Result<Option<Lock>, Trouble> {
    use std::{io::Write, os::fd::AsRawFd};
    let path = root.join("lock");
    let mut file = fs::OpenOptions::new().write(true).create(true).truncate(false).open(&path).map_err(|e| Trouble::at(&path, e))?;
    if unsafe { libc::flock(file.as_raw_fd(), libc::LOCK_EX | libc::LOCK_NB) } != 0 {
        let error = io::Error::last_os_error();
        return if error.kind() == io::ErrorKind::WouldBlock { Ok(None) } else { Err(Trouble::at(&path, error)) };
    }
    let _ = file.set_len(0).and_then(|_| file.write_all(std::process::id().to_string().as_bytes()));
    Ok(Some(Lock(file)))
}
/// Brings the launcher that is open to the front. The icon that was clicked may belong to another copy of it.
pub fn front(root: &Path) {
    let holder = fs::read_to_string(root.join("lock")).ok().and_then(|t| t.parse::<i32>().ok()).filter(|&id| id != std::process::id() as i32);
    let newer = ["launcher/a", "launcher/b"].iter().flat_map(|p| games(&root.join(p))).map(|id| id as i32);
    if let Some(app) = newer.chain(holder).filter_map(program_of).find_map(|p| bundle(&p).map(Path::to_path_buf)) { open(app); }
}
pub fn kill(id: u32) { unsafe { libc::kill(id as i32, libc::SIGKILL); } }
/// Opens another launcher the way the Finder does.
pub fn launch(program: &Path, word: &str) -> Result<(), Trouble> {
    let Some(app) = bundle(program) else { return Command::new(program).arg(word).spawn().map(|_| ()).map_err(|e| Trouble::at(program, e)) };
    let mut open = Command::new("/usr/bin/open");
    if super::sandbox().is_some() { for (name, value) in std::env::vars().filter(|v| v.0.starts_with("HELIOPAUSE_")) { open.arg("--env").arg(format!("{name}={value}")); } }
    let done = open.arg("-n").arg(app).args(["--args", word]).status().map_err(|e| Trouble::at(program, e))?;
    if done.success() { Ok(()) } else { Err(Trouble::new(Kind::Other, format!("{} does not open", app.display()))) }
}
pub fn remove_rest(_root: &Path) {}

const PROGRAM: &str = "Contents/MacOS/Heliopause";
/// Where the launcher behind the icon lives. Newer ones lie elsewhere, see `starter`. Some people put it into the folder for
/// everybody themselves.
fn placed() -> PathBuf {
    let shared = PathBuf::from("/Applications").join(BUNDLE);
    match own() {
        Some(app) if app.parent() == Some(&applications()) || app.parent() == shared.parent() => app,
        _ if super::sandbox().is_none() && shared.join(PROGRAM).is_file() => shared,
        _ => applications().join(BUNDLE),
    }
}
fn own() -> Option<PathBuf> { bundle(&std::env::current_exe().ok()?).map(Into::into) }

/// Puts the launcher behind the icon if there is none, or in place of an older one if this is a `newer` one from the internet.
pub fn place(root: &Path, _first: bool, newer: bool) -> Result<(), Trouble> {
    let (Some(own), target) = (own(), placed()) else { return Ok(()) };
    let read = |app: &Path| { let path = app.join(PROGRAM); fs::read(&path).map_err(|e| Trouble::at(&path, e)) };
    if own == target { return Ok(()); }
    if target.join(PROGRAM).is_file() && (!newer || own.starts_with(root.join("launcher")) || !super::may_replace(&own.join(PROGRAM), &target.join(PROGRAM))?) { return Ok(()); }
    let new = target.with_extension("new");
    let clear = || if new.exists() { fs::remove_dir_all(&new).map_err(|e| Trouble::at(&new, e)) } else { Ok(()) };
    fs::create_dir_all(target.parent().unwrap()).map_err(|e| Trouble::at(&target, e))?;
    clear()?;
    let done = Command::new("/bin/cp").arg("-R").arg(&own).arg(&new).status().map_err(Trouble::from)?;
    if !done.success() || read(&own)? != read(&new)? { let _ = clear(); return Err(Trouble::new(Kind::NoWrite, "the launcher could not be copied")); }
    let _ = Command::new("/usr/bin/xattr").args(["-dr", "com.apple.quarantine"]).arg(&new).status();
    // In one step, so that there is never half a launcher behind the icon. An old one changes places with it and goes.
    let name = |path: &Path| CString::new(path.as_os_str().as_bytes()).map_err(|e| Trouble::new(Kind::Other, e));
    let how = if target.exists() { libc::RENAME_SWAP } else { libc::RENAME_EXCL };
    if unsafe { libc::renamex_np(name(&new)?.as_ptr(), name(&target)?.as_ptr(), how) } != 0 { return Err(Trouble::at(&target, io::Error::last_os_error())); }
    clear()
}
pub fn remove(root: &Path) -> Result<(), Trouble> {
    let target = placed();
    fs::remove_dir_all(root).map_err(|e| Trouble::at(root, e))?;
    if target.exists() { fs::remove_dir_all(&target).map_err(|e| Trouble::at(&target, e))?; }
    Ok(())
}

pub fn logs() -> Vec<PathBuf> {
    let folder = home().join("Library/Logs/madebywelch/Heliopause");
    ["Player.log", "Player-prev.log"].iter().map(|n| folder.join(n)).collect()
}
fn ask(command: &str, words: &[&str]) -> String {
    Command::new(command).args(words).output().map(|o| String::from_utf8_lossy(&o.stdout).trim().to_string()).unwrap_or_default()
}
pub fn facts() -> Vec<(&'static str, String)> {
    let displays = ask("/usr/sbin/system_profiler", &["SPDisplaysDataType"]);
    let pick = |name: &str| displays.lines().filter_map(|l| l.trim().strip_prefix(name)).map(str::trim).collect::<Vec<_>>().join(", ");
    vec![
        ("System", format!("macOS {} ({})", ask("/usr/bin/sw_vers", &["-productVersion"]), ask("/usr/bin/sw_vers", &["-buildVersion"]))),
        ("Graphics card", pick("Chipset Model:")),
        ("Screen", pick("Resolution:")),
        ("Processor", ask("/usr/sbin/sysctl", &["-n", "machdep.cpu.brand_string"])),
        ("Memory", ask("/usr/sbin/sysctl", &["-n", "hw.memsize"]).parse::<u64>().map_or(String::new(), |b| format!("{} GB", b >> 30))),
    ]
}
/// Names that say who owns the computer.
pub fn names() -> Vec<String> {
    let host = ask("/bin/hostname", &[]);
    vec![std::env::var("USER").unwrap_or_default(), ask("/usr/bin/id", &["-F"]), host.trim_end_matches(".local").to_string(), ask("/usr/sbin/scutil", &["--get", "ComputerName"])]
}

/// For the one case where there is no window to say it in.
pub fn say(text: &str) { let _ = Command::new("/usr/bin/osascript").args(SAY).arg(text).status(); }
const SAY: [&str; 6] = ["-e", "on run argv", "-e", "display alert \"Heliopause\" message (item 1 of argv)", "-e", "end run"];

#[cfg(test)]
mod tests {
    #[test]
    fn the_script_of_the_last_word_is_valid() {
        let out = std::env::temp_dir().join(format!("heliopause-say-{}.scpt", std::process::id()));
        let done = std::process::Command::new("/usr/bin/osacompile").arg("-o").arg(&out).args(super::SAY).output().unwrap();
        let _ = std::fs::remove_file(&out);
        assert!(done.status.success(), "{}", String::from_utf8_lossy(&done.stderr));
    }
}

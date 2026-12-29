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

/// Wait on the game itself so the trial sees its exit status, not that of open -W.
pub fn start(program: &Path) -> io::Result<Child> {
    Command::new(program).spawn()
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
const ALTERNATE: &str = "Heliopause Updater.app";

#[derive(Clone, Copy, PartialEq, Eq)]
enum Icon { Vacant, Empty, Managed, Other }

// Only the directory chain of an interrupted copy. Even a hidden file rules it out.
fn empty_bundle(app: &Path) -> bool {
    let mut path = app.to_owned();
    for name in ["Contents", "MacOS"] {
        let Ok(mut entries) = fs::read_dir(&path) else { return false };
        let Some(Ok(entry)) = entries.next() else { return false };
        if entry.file_name() != name || entries.next().is_some() { return false; }
        path.push(name);
    }
    fs::read_dir(path).is_ok_and(|mut entries| entries.next().is_none())
}

fn icon(app: &Path) -> Icon { inspect(app, None) }

fn inspect(app: &Path, expected: Option<&[u8]>) -> Icon {
    match fs::symlink_metadata(app) {
        Err(e) if e.kind() == io::ErrorKind::NotFound => return Icon::Vacant,
        Ok(meta) if meta.is_dir() => (),
        _ => return Icon::Other,
    }
    for dir in ["Contents", "Contents/MacOS"] {
        if !fs::symlink_metadata(app.join(dir)).is_ok_and(|m| m.is_dir()) { return Icon::Other; }
    }
    if !matches!(fs::symlink_metadata(app.join("Contents/MacOS/Launcher")), Err(e) if e.kind() == io::ErrorKind::NotFound) {
        return Icon::Other;
    }
    let program = app.join(PROGRAM);
    match fs::symlink_metadata(&program) {
        Ok(meta) if meta.is_file() => (),
        Err(e) if e.kind() == io::ErrorKind::NotFound && empty_bundle(app) => return Icon::Empty,
        _ => return Icon::Other,
    }
    let Ok(data) = fs::read(program) else { return Icon::Other };
    if expected.is_some_and(|bytes| bytes != data) { return Icon::Other; }
    if super::installed_number(&data).is_some() ||
        cfg!(feature = "sample") && data.windows(crate::MARK.len()).any(|w| w == crate::MARK.as_bytes()) {
        Icon::Managed
    } else { Icon::Other }
}

// The Swift launcher has the same bundle name but a different program and local feed.
// Keep the second name even when the first later becomes free.
fn destination(user: &Path, shared: Option<&Path>, own: Option<&Path>) -> Option<(PathBuf, Icon)> {
    let local = user.join(BUNDLE);
    let alternate = user.join(ALTERNATE);
    let common = shared.map(|dir| dir.join(BUNDLE));
    if let Some(app) = own {
        if (app == local || app == alternate || Some(app) == common.as_deref()) && icon(app) == Icon::Managed {
            return Some((app.to_owned(), Icon::Managed));
        }
    }
    let primary = icon(&local);
    if primary == Icon::Managed { return Some((local, Icon::Managed)); }
    let second = icon(&alternate);
    if second == Icon::Managed { return Some((alternate, Icon::Managed)); }
    let public = common.as_deref().map_or(Icon::Vacant, icon);
    if public == Icon::Managed { return common.map(|app| (app, Icon::Managed)); }
    if matches!(primary, Icon::Vacant | Icon::Empty) && public == Icon::Vacant { return Some((local, primary)); }
    (second == Icon::Vacant).then_some((alternate, second))
}

fn placed(own: Option<&Path>) -> Option<(PathBuf, Icon)> {
    destination(&applications(), super::sandbox().is_none().then_some(Path::new("/Applications")), own)
}
fn own() -> Option<PathBuf> { bundle(&std::env::current_exe().ok()?).map(Into::into) }

/// Puts the launcher behind the icon if there is none, or in place of an older one if this is a `newer` one from the internet.
pub fn place(root: &Path, _first: bool, newer: bool) -> Result<(), Trouble> {
    let Some(own) = own() else { return Ok(()) };
    let (target, previous) = placed(Some(&own)).ok_or_else(|| Trouble::new(Kind::NoWrite, "both launcher names are occupied"))?;
    let read = |app: &Path| { let path = app.join(PROGRAM); fs::read(&path).map_err(|e| Trouble::at(&path, e)) };
    if own == target { return Ok(()); }
    if previous == Icon::Managed && (!newer || own.starts_with(root.join("launcher"))) { return Ok(()); }
    let original = if previous == Icon::Managed {
        let bytes = read(&target)?;
        if !super::may_replace(&own.join(PROGRAM), &target.join(PROGRAM))? { return Ok(()); }
        Some(bytes)
    } else { None };
    // An external copy can change the destination despite the launcher lock.
    let unchanged = |app: &Path| inspect(app, original.as_deref()) == previous;
    fs::create_dir_all(target.parent().unwrap()).map_err(|e| Trouble::at(&target, e))?;
    let stage = target.with_extension(format!("new-{}", std::process::id()));
    fs::create_dir(&stage).map_err(|e| Trouble::at(&stage, e))?;
    let new = stage.join(BUNDLE);
    let clear = || fs::remove_dir_all(&stage).map_err(|e| Trouble::at(&stage, e));
    let copy = || {
        let done = Command::new("/bin/cp").arg("-R").arg(&own).arg(&new).status().map_err(Trouble::from)?;
        if !done.success() || read(&own)? != read(&new)? { return Err(Trouble::new(Kind::NoWrite, "the launcher could not be copied")); }
        Ok(())
    };
    if let Err(error) = copy() { let _ = clear(); return Err(error); }
    let _ = Command::new("/usr/bin/xattr").args(["-dr", "com.apple.quarantine"]).arg(&new).status();
    // In one step, so that there is never half a launcher behind the icon. An old one changes places with it and goes.
    let name = |path: &Path| CString::new(path.as_os_str().as_bytes()).map_err(|e| Trouble::new(Kind::Other, e));
    let how = if previous != Icon::Vacant {
        if !unchanged(&target) { clear()?; return Err(Trouble::new(Kind::NoWrite, "launcher changed during installation")); }
        libc::RENAME_SWAP
    } else { libc::RENAME_EXCL };
    if unsafe { libc::renamex_np(name(&new)?.as_ptr(), name(&target)?.as_ptr(), how) } != 0 {
        let error = io::Error::last_os_error();
        let _ = clear();
        return Err(Trouble::at(&target, error));
    }
    if previous != Icon::Vacant && !unchanged(&new) {
        return Err(Trouble::new(Kind::NoWrite, format!("unexpected bundle retained at {}", new.display())));
    }
    clear()
}
pub fn remove(root: &Path) -> Result<(), Trouble> {
    let target = placed(own().as_deref());
    fs::remove_dir_all(root).map_err(|e| Trouble::at(root, e))?;
    if let Some((target, Icon::Managed)) = target {
        if icon(&target) == Icon::Managed { fs::remove_dir_all(&target).map_err(|e| Trouble::at(&target, e))?; }
    }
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

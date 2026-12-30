use crate::trouble::{Kind, Trouble};
use std::{fs, io, os::windows::{fs::OpenOptionsExt, process::CommandExt}, path::{Path, PathBuf}, process::{Child, Command}};
use windows::{core::{w, Interface, BOOL, GUID, HSTRING, PCWSTR, PWSTR}, Win32::{
    Foundation::*, Graphics::Gdi::{EnumDisplayDevicesW, DISPLAY_DEVICEW, DISPLAY_DEVICE_ACTIVE}, Storage::FileSystem::GetDiskFreeSpaceExW,
    System::{Com::*, Diagnostics::ToolHelp::*, Registry::*, SystemInformation::*, Threading::*},
    UI::{Shell::*, WindowsAndMessaging::*}}};

const PROGRAM: &str = "Heliopause.exe";
const SHORTCUT: &str = "Heliopause.lnk";
const ENTRY: PCWSTR = w!("Software\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\Heliopause");

pub fn plain(path: PathBuf) -> PathBuf {
    match path.to_str().and_then(|p| p.strip_prefix("\\\\?\\")) { Some(p) if !p.starts_with("UNC") => p.into(), _ => path }
}
fn known(id: &GUID) -> Option<PathBuf> {
    unsafe {
        let text: PWSTR = SHGetKnownFolderPath(id, KF_FLAG_DEFAULT, None).ok()?;
        let path = text.to_string().ok().map(PathBuf::from);
        CoTaskMemFree(Some(text.0.cast()));
        path
    }
}
pub fn root() -> PathBuf {
    super::sandbox().unwrap_or_else(|| known(&FOLDERID_LocalAppData).or_else(|| std::env::var_os("LOCALAPPDATA").map(Into::into))
        .unwrap_or_else(|| "C:\\Heliopause".into()).join("Programs\\Heliopause"))
}
pub fn desktop() -> PathBuf { known(&FOLDERID_Desktop).unwrap_or_else(root) }

pub fn free(path: &Path) -> u64 {
    let mut free = 0u64;
    unsafe { if GetDiskFreeSpaceExW(&HSTRING::from(path), Some(&mut free), None, None).is_ok() { free } else { u64::MAX } }
}
/// Windows builds hold no links.
pub fn link(_target: &str, path: &Path) -> Result<(), Trouble> { Err(Trouble::spoiled(format!("{} is a link", path.display()))) }
/// The same file under a second name. It costs no room and no time. Discs without that get a copy.
/// Says whether bytes were written that still have to reach the disk.
pub fn take(from: &Path, to: &Path) -> io::Result<bool> { fs::hard_link(from, to).map(|_| false).or_else(|_| fs::copy(from, to).map(|_| true)) }
pub fn held(meta: &fs::Metadata) -> u64 { meta.len() }
pub fn program(_path: &Path, _yes: bool) -> Result<(), Trouble> { Ok(()) }

pub fn games(builds: &Path) -> Vec<u32> {
    let home = builds.to_string_lossy().to_lowercase() + "\\";
    let mut found = Vec::new();
    unsafe {
        let Ok(all) = CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0) else { return found };
        let mut entry = PROCESSENTRY32W { dwSize: size_of::<PROCESSENTRY32W>() as u32, ..Default::default() };
        let mut more = Process32FirstW(all, &mut entry).is_ok();
        while more {
            if let Ok(process) = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, entry.th32ProcessID) {
                let (mut text, mut size) = ([0u16; 2048], 2048u32);
                if QueryFullProcessImageNameW(process, PROCESS_NAME_WIN32, PWSTR(text.as_mut_ptr()), &mut size).is_ok() &&
                    Some(String::from_utf16_lossy(&text[..size as usize]).to_lowercase()).is_some_and(|p| p.starts_with(&home) && super::is_game(Path::new(&p))) { found.push(entry.th32ProcessID); }
                let _ = CloseHandle(process);
            }
            more = Process32NextW(all, &mut entry).is_ok();
        }
        let _ = CloseHandle(all);
    }
    found
}

pub fn start(program: &Path) -> io::Result<Child> { Command::new(program).current_dir(program.parent().unwrap()).spawn() }

unsafe extern "system" fn raise(window: HWND, id: LPARAM) -> BOOL {
    let mut owner = 0;
    GetWindowThreadProcessId(window, Some(&mut owner));
    if owner as isize != id.0 || !IsWindowVisible(window).as_bool() { return true.into(); }
    if IsIconic(window).as_bool() { let _ = ShowWindow(window, SW_RESTORE); }
    let _ = SetForegroundWindow(window);
    false.into()
}
pub fn show(id: u32, _program: Option<&Path>) { unsafe { let _ = EnumWindows(Some(raise), LPARAM(id as isize)); } }

fn open(what: &str) { unsafe { ShellExecuteW(None, w!("open"), &HSTRING::from(what), None, None, SW_SHOWNORMAL); } }
pub fn reveal(path: &Path) { let _ = Command::new("explorer.exe").raw_arg(format!("/select,\"{}\"", path.display())).spawn(); }
pub fn set_clock() { open("ms-settings:dateandtime"); }
pub fn log_in() { open("http://www.msftconnecttest.com/redirect"); }
pub fn make_room() { open("ms-settings:storagesense"); }

pub struct Lock(#[allow(dead_code)] fs::File);
/// Nothing if another launcher has it. An error if nobody can have it.
pub fn lock(root: &Path) -> Result<Option<Lock>, Trouble> {
    let path = root.join("lock");
    match fs::OpenOptions::new().write(true).create(true).truncate(false).share_mode(0).open(&path).map_err(|e| Trouble::at(&path, e)) {
        Ok(file) => Ok(Some(Lock(file))),
        Err(t) if t.kind == Kind::Held => Ok(None),
        Err(t) => Err(t),
    }
}
/// Brings the launcher that is already open to the front.
pub fn front(_root: &Path) {
    unsafe {
        if let Ok(window) = FindWindowW(None, &HSTRING::from(crate::view::TITLE)) {
            if IsIconic(window).as_bool() { let _ = ShowWindow(window, SW_RESTORE); }
            let _ = SetForegroundWindow(window);
        }
    }
}

pub fn kill(id: u32) { unsafe { if let Ok(process) = OpenProcess(PROCESS_TERMINATE, false, id) { let _ = TerminateProcess(process, 1); let _ = CloseHandle(process); } } }
pub fn launch(program: &Path, word: &str) -> Result<(), Trouble> { Command::new(program).arg(word).spawn().map(|_| ()).map_err(|e| Trouble::at(program, e)) }

/// The launcher behind the icon. Newer ones lie elsewhere, see `starter`.
fn placed(root: &Path) -> PathBuf { root.join(PROGRAM) }

/// Puts the launcher in its folder, with the two shortcuts and the entry for removing it. No administrator is needed.
/// Later only if it is gone, or in place of an older one if this is a `newer` one from the internet. A shortcut that somebody
/// threw away stays away. One that cannot be made does not hold up the others.
pub fn place(root: &Path, first: bool, newer: bool) -> Result<(), Trouble> {
    let target = placed(root);
    let own = std::env::current_exe().map_err(Trouble::from)?;
    let read = |path: &Path| fs::read(path).map_err(|e| Trouble::at(path, e));
    let gone = !target.is_file();
    // Written, not copied: a copy would carry the mark "from the internet" along, and Windows would ask at every start.
    if gone || newer && !own.starts_with(root) && super::may_replace(&own, &target)? { crate::store::write_whole(&target, &read(&own)?)?; }
    if !first && !gone {
        // An update runs from a slot. Keep the original starter as the fallback and
        // give its existing shortcuts an icon that survives either slot being reused.
        let icon = root.join("BowShock.ico");
        if own.starts_with(root.join("launcher")) {
            if !icon.is_file() { crate::store::write_whole(&icon, include_bytes!("../../windows/heliopause.ico"))?; }
            let mut result = Ok(());
            for file in shortcuts().into_iter().map(|folder| folder.join(SHORTCUT)).filter(|file| file.is_file()) {
                result = result.and(refresh_icon(&file, &target, &icon).map_err(|e| Trouble::at(&file, io::Error::from(e))));
            }
            return result;
        }
        return Ok(());
    }
    let mut result = Ok(());
    for folder in shortcuts() { result = result.and(shortcut(&target, &folder.join(SHORTCUT))); }
    result.and(entry(root, &target)).map_err(|e| Trouble::from(io::Error::from(e)))
}
fn shortcuts() -> Vec<PathBuf> { [known(&FOLDERID_Desktop), known(&FOLDERID_Programs)].into_iter().flatten().collect() }

fn refresh_icon(file: &Path, target: &Path, icon: &Path) -> windows::core::Result<()> {
    unsafe {
        let _ = CoInitializeEx(None, COINIT_APARTMENTTHREADED);
        let link: IShellLinkW = CoCreateInstance(&ShellLink, None, CLSCTX_INPROC_SERVER)?;
        let saved: IPersistFile = link.cast()?;
        let path = HSTRING::from(file);
        saved.Load(&path, STGM_READ)?;
        let mut dest = [0u16; 32768];
        link.GetPath(&mut dest, std::ptr::null_mut(), SLGP_RAWPATH.0 as u32)?;
        if Path::new(&PCWSTR(dest.as_ptr()).to_string()?) != target { return Ok(()); }
        // Preserve a custom icon and leave an already updated link alone.
        let mut index = 0;
        link.GetIconLocation(&mut dest, &mut index)?;
        if dest[0] == 0 {
            link.SetIconLocation(&HSTRING::from(icon), 0)?;
            saved.Save(&path, true)?;
        }
        Ok(())
    }
}

fn shortcut(target: &Path, file: &Path) -> windows::core::Result<()> {
    unsafe {
        let _ = CoInitializeEx(None, COINIT_APARTMENTTHREADED);
        let link: IShellLinkW = CoCreateInstance(&ShellLink, None, CLSCTX_INPROC_SERVER)?;
        link.SetPath(&HSTRING::from(target))?;
        link.SetWorkingDirectory(&HSTRING::from(target.parent().unwrap()))?;
        link.SetDescription(w!("Play Heliopause"))?;
        link.cast::<IPersistFile>()?.Save(&HSTRING::from(file), true)
    }
}
fn entry(root: &Path, target: &Path) -> windows::core::Result<()> {
    unsafe {
        let mut key = HKEY::default();
        RegCreateKeyExW(HKEY_CURRENT_USER, ENTRY, None, None, REG_OPTION_NON_VOLATILE, KEY_WRITE, None, &mut key, None).ok()?;
        let text = |name: PCWSTR, value: &str| {
            let wide: Vec<u8> = value.encode_utf16().chain([0]).flat_map(u16::to_le_bytes).collect();
            RegSetValueExW(key, name, None, REG_SZ, Some(&wide)).ok()
        };
        let done = text(w!("DisplayName"), "Heliopause")
            .and_then(|_| text(w!("DisplayIcon"), &target.display().to_string()))
            .and_then(|_| text(w!("Publisher"), "madebywelch"))
            .and_then(|_| text(w!("InstallLocation"), &root.display().to_string()))
            .and_then(|_| text(w!("UninstallString"), &format!("\"{}\" --remove", target.display())))
            .and_then(|_| RegSetValueExW(key, w!("NoModify"), None, REG_DWORD, Some(&1u32.to_le_bytes())).ok())
            .and_then(|_| RegSetValueExW(key, w!("NoRepair"), None, REG_DWORD, Some(&1u32.to_le_bytes())).ok());
        let _ = RegCloseKey(key);
        done
    }
}

/// Takes everything away again. Saved games lie elsewhere and stay.
pub fn remove(root: &Path) -> Result<(), Trouble> {
    let own = std::env::current_exe().map_err(Trouble::from)?;
    // The program that runs cannot delete itself, but it can move to the folder for passing files, which Windows empties.
    if own.starts_with(root) {
        let away = std::env::temp_dir().join(format!("heliopause-{}.exe", std::process::id()));
        if fs::rename(&own, &away).is_err() { let _ = fs::rename(&own, own.with_extension("gone")); }
    }
    for folder in shortcuts() { let _ = fs::remove_file(folder.join(SHORTCUT)); }
    unsafe { let _ = RegDeleteTreeW(HKEY_CURRENT_USER, ENTRY); }
    let mut result = Ok(());
    for entry in fs::read_dir(root).map_err(|e| Trouble::at(root, e))?.flatten() {
        let path = entry.path();
        if path.file_name().is_some_and(|n| n == "lock") || path == own.with_extension("gone") { continue; }
        let done = if path.is_dir() { fs::remove_dir_all(&path) } else { fs::remove_file(&path) };
        if let Err(e) = done { result = Err(Trouble::at(&path, e)); }
    }
    result
}
/// Last step, when the lock is given back.
pub fn remove_rest(root: &Path) { let _ = fs::remove_file(root.join("lock")); let _ = fs::remove_dir(root); }

pub fn logs() -> Vec<PathBuf> {
    let Some(low) = known(&FOLDERID_LocalAppDataLow) else { return Vec::new() };
    let mut found: Vec<PathBuf> = ["Player.log", "Player-prev.log"].iter().map(|n| low.join("madebywelch\\Heliopause").join(n)).collect();
    // What Unity writes after a crash. The memory picture next to it stays out: it can hold anything.
    let crashes = std::env::temp_dir().join("madebywelch\\Heliopause\\Crashes");
    let mut folders: Vec<PathBuf> = fs::read_dir(crashes).into_iter().flatten().flatten().map(|e| e.path()).collect();
    folders.sort();
    if let Some(last) = folders.last() { found.push(last.join("error.log")); }
    found
}

fn registry(root: HKEY, path: &str, name: &str) -> Option<String> {
    unsafe {
        let (mut data, mut size, mut kind) = ([0u8; 1024], 1022u32, REG_NONE);
        RegGetValueW(root, &HSTRING::from(path), &HSTRING::from(name), RRF_RT_ANY, Some(&mut kind), Some(data.as_mut_ptr().cast()), Some(&mut size)).ok().ok()?;
        if kind == REG_DWORD { return Some(u32::from_le_bytes(data[..4].try_into().ok()?).to_string()); }
        let wide: Vec<u16> = data[..size as usize].chunks_exact(2).map(|b| u16::from_le_bytes([b[0], b[1]])).take_while(|&c| c != 0).collect();
        Some(String::from_utf16_lossy(&wide).trim().to_string())
    }
}
pub fn active_cards() -> Vec<String> {
    let mut cards = Vec::new();
    unsafe {
        for i in 0..16 {
            let mut device = DISPLAY_DEVICEW { cb: size_of::<DISPLAY_DEVICEW>() as u32, ..Default::default() };
            if !EnumDisplayDevicesW(None, i, &mut device, 0).as_bool() { break; }
            let end = device.DeviceString.iter().position(|&c| c == 0).unwrap_or(0);
            let card = String::from_utf16_lossy(&device.DeviceString[..end]);
            if device.StateFlags.contains(DISPLAY_DEVICE_ACTIVE) && !card.is_empty() && !cards.contains(&card) { cards.push(card); }
        }
    }
    cards
}
pub fn facts() -> Vec<(&'static str, String)> {
    const VERSION: &str = "SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion";
    let ask = |name| registry(HKEY_LOCAL_MACHINE, VERSION, name).unwrap_or_default();
    let build = ask("CurrentBuild");
    // Windows 11 still calls itself 10 here.
    let name = if build.parse::<u32>().unwrap_or(0) >= 22000 { ask("ProductName").replace("Windows 10", "Windows 11") } else { ask("ProductName") };
    let mut cards = Vec::new();
    for i in 0..16 {
        let path = format!("SYSTEM\\CurrentControlSet\\Control\\Class\\{{4d36e968-e325-11ce-bfc1-08002be10318}}\\{i:04}");
        if let Some(card) = registry(HKEY_LOCAL_MACHINE, &path, "DriverDesc") {
            cards.push(format!("{card} (driver {})", registry(HKEY_LOCAL_MACHINE, &path, "DriverVersion").unwrap_or_default()));
        }
    }
    for card in active_cards() {
        if !cards.iter().any(|c| c.starts_with(&card)) { cards.push(card); }
    }
    let mut memory = MEMORYSTATUSEX { dwLength: size_of::<MEMORYSTATUSEX>() as u32, ..Default::default() };
    let screen = unsafe {
        let _ = GlobalMemoryStatusEx(&mut memory);
        format!("{} x {}", GetSystemMetrics(SM_CXSCREEN), GetSystemMetrics(SM_CYSCREEN))
    };
    vec![
        ("System", format!("{name} {} (build {build}.{})", ask("DisplayVersion"), ask("UBR"))),
        ("Graphics card", cards.join(", ")),
        ("Screen", screen),
        ("Processor", registry(HKEY_LOCAL_MACHINE, "HARDWARE\\DESCRIPTION\\System\\CentralProcessor\\0", "ProcessorNameString").unwrap_or_default()),
        ("Memory", format!("{} GB", (memory.ullTotalPhys as f64 / (1u64 << 30) as f64).round())),
    ]
}
pub fn names() -> Vec<String> { ["USERNAME", "COMPUTERNAME", "USERDOMAIN"].iter().filter_map(|n| std::env::var(n).ok()).collect() }

/// For the one case where there is no window to say it in.
pub fn say(text: &str) { unsafe { MessageBoxW(None, &HSTRING::from(text), w!("Heliopause"), MB_OK); } }

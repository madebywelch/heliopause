//! "Something is wrong": one zip on the desktop with what helps to find a fault, and nothing that says who sent it.
use crate::{net::now, platform, trouble::Trouble, LAUNCHER};
use flate2::{write::DeflateEncoder, Compression, Crc};
use std::{fs, io::{Read, Seek, SeekFrom, Write}, path::{Path, PathBuf}};

/// The end of a log says most, and a mail takes only so much.
const LOG_LIMIT: u64 = 8 * 1024 * 1024;

/// The launcher's own short diary, kept small.
pub fn note(root: &Path, text: &str) {
    let path = root.join("launcher.log");
    if fs::metadata(&path).is_ok_and(|m| m.len() > 512 * 1024) { let _ = fs::rename(&path, root.join("launcher-old.log")); }
    if let Ok(mut file) = fs::OpenOptions::new().append(true).create(true).open(path) { let _ = writeln!(file, "{} {text}", date(now())); }
}

pub fn date(seconds: u64) -> String {
    let (days, rest) = (seconds as i64 / 86400, seconds % 86400);
    // Civil date from days, after Howard Hinnant.
    let z = days + 719468; let era = z.div_euclid(146097); let doe = z.rem_euclid(146097);
    let yoe = (doe - doe / 1460 + doe / 36524 - doe / 146096) / 365;
    let doy = doe - (365 * yoe + yoe / 4 - yoe / 100); let mp = (5 * doy + 2) / 153;
    let (d, m) = (doy - (153 * mp + 2) / 5 + 1, if mp < 10 { mp + 3 } else { mp - 9 });
    format!("{:04}-{m:02}-{d:02} {:02}.{:02}.{:02}", yoe + era * 400 + (m <= 2) as i64, rest / 3600, rest / 60 % 60, rest % 60)
}

pub fn make(root: &Path, desktop: &Path, logs: &[PathBuf], names: &[String], facts: &[(&str, String)], build: Option<u32>) -> Result<PathBuf, Trouble> {
    let clean = Clean::new(names);
    let mut text = format!("Heliopause\nBuild: {}\nLauncher: {LAUNCHER}\nMade: {} UTC\n", build.map_or("none".into(), |b| format!("{b:04}")), date(now()));
    for (name, value) in facts { text += &format!("{name}: {}\n", clean.line(value)); }
    text += &format!("Free on the disk: {}\n", crate::trouble::size(platform::free(root)));
    let mut parts = vec![("report.txt".to_string(), text.into_bytes())];
    for path in logs.iter().cloned().chain([root.join("launcher.log")]) {
        let Ok(mut file) = fs::File::open(&path) else { continue };
        let length = file.metadata().map_or(0, |m| m.len());
        let _ = file.seek(SeekFrom::Start(length.saturating_sub(LOG_LIMIT)));
        let mut data = Vec::new();
        let _ = file.take(LOG_LIMIT).read_to_end(&mut data);
        let cleaned: String = String::from_utf8_lossy(&data).lines().map(|l| clean.line(l) + "\n").collect();
        parts.push((path.file_name().unwrap().to_string_lossy().into_owned(), cleaned.into_bytes()));
    }
    fs::create_dir_all(desktop).map_err(|e| Trouble::at(desktop, e))?;
    let target = desktop.join(format!("Heliopause report {}.zip", date(now())));
    crate::store::write_whole(&target, &zip(&parts))?;
    Ok(target)
}

/// Takes names, folders of a person, mail and network addresses out of a line.
pub struct Clean { names: Vec<String> }
impl Clean {
    pub fn new(names: &[String]) -> Clean {
        let mut names: Vec<String> = names.iter().flat_map(|n| std::iter::once(n.clone()).chain(n.split_whitespace().map(Into::into)))
            .map(|n| n.trim().to_lowercase()).filter(|n| n.chars().count() >= 3 && !["the", "pro", "mac", "macbook", "windows", "user", "admin", "heliopause", "desktop", "studio"].contains(&n.as_str())).collect();
        names.sort_by_key(|n| std::cmp::Reverse(n.len()));
        names.dedup();
        Clean { names }
    }
    pub fn line(&self, line: &str) -> String {
        let mut line = self.folders(line);
        for name in &self.names { line = replace(&line, name); }
        line.split_inclusive(|c: char| c.is_whitespace() || "\"'()[]<>,;=".contains(c)).map(address).collect()
    }
    /// The part after Users is a person, also when it is not the one at this computer.
    fn folders(&self, line: &str) -> String {
        let (mut out, mut rest) = (String::new(), line);
        while let Some(at) = ["/users/", "\\users\\", "\\\\users\\\\", "/users\\", "\\users/", "/home/"].iter().filter_map(|m| rest.to_ascii_lowercase().find(m).map(|i| i + m.len())).min() {
            out += &rest[..at];
            rest = &rest[at..];
            let end = rest.find(['/', '\\', '"', '\'', ':', '\n']).unwrap_or(rest.len());
            if &rest[..end] == "Shared" || &rest[..end] == "Public" { continue; }
            out += "NAME";
            rest = &rest[end..];
        }
        out + rest
    }
}
fn replace(line: &str, name: &str) -> String {
    let low = line.to_lowercase();
    // Matches arrive in order. Walk the original once, rejecting offsets inside
    // an expansion (İ -> i + combining dot). Equal total lengths can hide shifts.
    let mut chars = line.chars();
    let mut lower_at = 0;
    let mut original = |at: usize| {
        while lower_at < at {
            lower_at += chars.next()?.to_lowercase().map(char::len_utf8).sum::<usize>();
        }
        (lower_at == at).then_some(line.len() - chars.as_str().len())
    };
    let (mut out, mut from) = (String::new(), 0);
    for (at, _) in low.match_indices(name) {
        let Some(i) = original(at) else { continue };
        let Some(end) = original(at + name.len()) else { continue };
        if line[..i].chars().next_back().is_some_and(char::is_alphanumeric)
            || line[end..].chars().next().is_some_and(char::is_alphanumeric) { continue; }
        out += &line[from..i];
        out += "NAME";
        from = end;
    }
    out + &line[from..]
}
fn address(word: &str) -> String {
    let core = word.trim_end_matches(|c: char| c.is_whitespace() || "\"'()[]<>,;=.".contains(c));
    let tail = &word[core.len()..];
    let bare = core.split_once("://").map_or(core, |(_, rest)| rest).split('/').next().unwrap();
    let host = bare.rsplit_once(':').filter(|(h, p)| !h.contains(':') && p.chars().all(|c| c.is_ascii_digit())).map_or(bare, |(h, _)| h);
    let four = host.parse::<std::net::Ipv4Addr>().is_ok_and(|a| !a.is_loopback() && !a.is_unspecified()) ;
    let six = core.matches(':').count() >= 2 && core.split('%').next().unwrap().parse::<std::net::Ipv6Addr>().is_ok_and(|a| !a.is_loopback() && !a.is_unspecified());
    let mail = core.split_once('@').is_some_and(|(a, b)| !a.is_empty() && b.contains('.') && !b.contains('/'));
    if four || six { format!("ADDRESS{tail}") } else if mail { format!("MAIL{tail}") } else { word.into() }
}

/// A plain zip: every part deflated, then the table.
fn zip(parts: &[(String, Vec<u8>)]) -> Vec<u8> {
    let (mut out, mut table) = (Vec::new(), Vec::new());
    for (name, data) in parts {
        let mut crc = Crc::new(); crc.update(data);
        let mut packer = DeflateEncoder::new(Vec::new(), Compression::default());
        packer.write_all(data).unwrap();
        let packed = packer.finish().unwrap();
        let at = out.len() as u32;
        let mut head = Vec::new();
        for v in [20u16, 0x0800, 8, 0, 0x21] { head.extend(v.to_le_bytes()); }
        for v in [crc.sum(), packed.len() as u32, data.len() as u32] { head.extend(v.to_le_bytes()); }
        head.extend((name.len() as u16).to_le_bytes()); head.extend(0u16.to_le_bytes());
        out.extend(0x04034b50u32.to_le_bytes()); out.extend(&head); out.extend(name.as_bytes()); out.extend(&packed);
        table.extend(0x02014b50u32.to_le_bytes()); table.extend(20u16.to_le_bytes()); table.extend(&head);
        table.extend([0u8; 10]); table.extend(at.to_le_bytes()); table.extend(name.as_bytes());
    }
    let (at, count) = (out.len() as u32, parts.len() as u16);
    out.extend(&table);
    out.extend(0x06054b50u32.to_le_bytes()); out.extend([0u8; 4]);
    out.extend(count.to_le_bytes()); out.extend(count.to_le_bytes());
    out.extend((table.len() as u32).to_le_bytes()); out.extend(at.to_le_bytes()); out.extend(0u16.to_le_bytes());
    out
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn names_across_unicode_boundaries() {
        let clean = Clean::new(&["Mira".into(), "İpek".into(), "Kai".into(), "Mac".into()]);
        assert_eq!(clean.line("MiRa mirage MAC MIRA"), "NAME mirage MAC NAME");
        assert_eq!(clean.line("MIRA İ🌙mIrA🌙İ mIRA"), "NAME İ🌙NAME🌙İ NAME");
        assert_eq!(clean.line("İpEk i\u{307}PEK İpekyolu"), "NAME NAME İpekyolu");
        assert_eq!(clean.line("東京Mira Mira٣ Kai KAİ"), "東京Mira Mira٣ NAME KAİ");
        // Two expansions and one contraction cancel in bytes, but shift the middle.
        assert_eq!(clean.line("İİ Mira 🌙K"), "İİ NAME 🌙K");
    }

    #[cfg(feature = "publish")] // The ZIP reader is available in the offline publish tests.
    #[test]
    fn local_zip_removes_names_from_facts_and_logs() {
        let dir = tempfile::tempdir().unwrap();
        let root = dir.path();
        fs::write(root.join("launcher.log"), "MiRa İ MIRA mirage\nİpEk /home/test/log 192.0.2.1\n").unwrap();
        let names = ["Mira".into(), "İpek".into()];
        let facts = [("Host", "🌙mIRA İ İPEK".into())];
        let path = make(root, root, &[], &names, &facts, None).unwrap();
        let mut archive = zip::ZipArchive::new(fs::File::open(path).unwrap()).unwrap();
        let mut report = String::new();
        archive.by_name("report.txt").unwrap().read_to_string(&mut report).unwrap();
        assert!(report.lines().any(|line| line == "Host: 🌙NAME İ NAME"));
        let mut log = String::new();
        archive.by_name("launcher.log").unwrap().read_to_string(&mut log).unwrap();
        assert_eq!(log, "NAME İ NAME mirage\nNAME /home/NAME/log ADDRESS\n");
    }

    #[test]
    fn nobody_is_named() {
        let clean = Clean::new(&["Mary".into(), "MARY-PC".into(), "Mary Miller".into()]);
        let users = "/Users";
        assert_eq!(clean.line(&format!("Loaded {users}/Shared/a and {users}/guest/b")),
                   format!("Loaded {users}/Shared/a and {users}/NAME/b"));
        for (from, to) in [
            ("C:\\Users\\mary\\AppData\\x.log", "C:\\Users\\NAME\\AppData\\x.log"),
            ("C:/Users/Old Joe/AppData", "C:/Users/NAME/AppData"),
            ("host MARY-PC says hello, Miller", "host NAME says hello, NAME"),
            ("summary of rosemary", "summary of rosemary"),
            ("connect to 192.168.1.20:7777, then 127.0.0.1:80", "connect to ADDRESS, then 127.0.0.1:80"),
            ("c:\\users\\bo\\x", "c:\\users\\NAME\\x"),
            ("GET https://203.0.113.9:80/a and 192.168.1.0/24", "GET ADDRESS and ADDRESS"),
            ("peer fe80::1c2b:3aff:fe00:1 joined", "peer ADDRESS joined"),
            ("version 6000.7.1f1 took 0.5 s at 12:30:15", "version 6000.7.1f1 took 0.5 s at 12:30:15"),
            ("ask mary.m@example.org now", "ask MAIL now"),
        ] { assert_eq!(clean.line(from), to); }
        assert_eq!(date(1_798_416_000), "2026-12-28 00.00.00");
    }
}

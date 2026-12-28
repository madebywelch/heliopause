//! What a feed holds. `feed.json` is small and signed. It names one list for each system, and a list names
//! every file of a build, cut in pieces. Pieces lie in packs, which never change, so that a feed is a few hundred plain files.
//! The hash of a list stands in the signed part, and the hash of every piece stands in the list.
use crate::trouble::Trouble;
use base64::{engine::general_purpose::STANDARD as BASE64, Engine};
use ed25519_dalek::{Signature, VerifyingKey};
use serde::{Deserialize, Serialize};
use std::{collections::{BTreeMap, HashSet}, io::Read};

pub const FEED: &str = "feed.json";
pub const FEED_LIMIT: u64 = 256 * 1024;
pub const LIST_LIMIT: u64 = 64 * 1024 * 1024;
pub const PIECE_LIMIT: u32 = 256 * 1024;
#[cfg(windows)]
pub const SYSTEM: &str = "windows";
#[cfg(not(windows))]
pub const SYSTEM: &str = "mac";

#[derive(Clone, Debug, PartialEq, Serialize, Deserialize)]
pub struct Envelope { pub payload: String, pub signature: String }

#[derive(Clone, Debug, PartialEq, Serialize, Deserialize)]
pub struct Feed {
    pub format: u32,
    /// Seconds since 1970 at publishing. A feed older than the last one seen is not an update.
    pub serial: u64,
    /// The oldest launcher that understands this feed. An older one replaces itself before anything else.
    #[serde(default)]
    pub needs: u32,
    pub games: BTreeMap<String, Release>,
    #[serde(default)]
    pub launchers: BTreeMap<String, Release>,
    /// The address where lists and packs lie, if it is not the one this feed came from. A copy of a feed at the second address
    /// of the launcher leads everybody to the new place when the first one is lost.
    #[serde(default, skip_serializing_if = "Option::is_none")]
    pub place: Option<String>,
}

#[derive(Clone, Debug, PartialEq, Serialize, Deserialize)]
pub struct Release {
    pub build: u32,
    /// File name of the list and its hash as it lies in the feed.
    pub list: String,
    pub hash: String,
    /// Size on disk, and size of a first download.
    pub bytes: u64,
    pub load: u64,
    /// The program to start, relative to the folder of the build.
    pub run: String,
    #[serde(default)]
    pub notes: Vec<String>,
}

#[derive(Clone, Debug, Default, PartialEq, Serialize, Deserialize)]
#[serde(into = "Paper", try_from = "Paper")]
pub struct List { pub packs: Vec<Pack>, pub pieces: Vec<Piece>, pub files: Vec<Item> }

#[derive(Clone, Debug, PartialEq, Serialize, Deserialize)]
pub struct Pack { pub name: String, pub bytes: u64 }

#[derive(Clone, Debug, PartialEq)]
pub struct Piece { pub hash: String, pub bytes: u32, pub pack: u32, pub offset: u64, pub packed: u32 }

#[derive(Clone, Debug, PartialEq)]
pub struct Item { pub path: String, pub program: bool, pub link: Option<String>, pub pieces: Vec<u32> }

/// How a list is written down. It travels with every update, and a build has thousands of pieces, so everything that can be
/// told from the piece before is left out. What remains is little more than the hashes.
#[derive(Clone, Serialize, Deserialize)]
struct Paper {
    packs: Vec<Pack>,
    /// All hashes in one line, `MARK` letters each.
    hashes: String,
    bytes: Vec<u32>,
    packed: Vec<u32>,
    /// The pack of a piece, as the step from the piece before.
    pack: Vec<i64>,
    /// Where a piece begins, as the distance from the end of the piece before in the same pack.
    gap: Vec<i64>,
    files: Vec<Entry>,
}
#[derive(Clone, Serialize, Deserialize)]
struct Entry {
    #[serde(rename = "p")] path: String,
    #[serde(rename = "x", default, skip_serializing_if = "std::ops::Not::not")] program: bool,
    #[serde(rename = "l", default, skip_serializing_if = "Option::is_none")] link: Option<String>,
    /// Pieces that follow each other: the first and how many.
    #[serde(rename = "c", default, skip_serializing_if = "Vec::is_empty")] runs: Vec<(u32, u32)>,
}

impl From<List> for Paper {
    fn from(list: List) -> Paper {
        let mut paper = Paper { packs: list.packs, hashes: String::new(), bytes: vec![], packed: vec![], pack: vec![], gap: vec![], files: vec![] };
        let (mut last, mut ends) = (0i64, vec![0i64; paper.packs.len()]);
        for piece in list.pieces {
            paper.hashes += &piece.hash;
            paper.bytes.push(piece.bytes);
            paper.packed.push(piece.packed);
            paper.pack.push(piece.pack as i64 - last);
            paper.gap.push(piece.offset as i64 - ends[piece.pack as usize]);
            last = piece.pack as i64;
            ends[piece.pack as usize] = piece.offset as i64 + piece.packed as i64;
        }
        for item in list.files {
            let mut runs: Vec<(u32, u32)> = vec![];
            for i in item.pieces { match runs.last_mut() { Some((first, count)) if *first + *count == i => *count += 1, _ => runs.push((i, 1)) } }
            paper.files.push(Entry { path: item.path, program: item.program, link: item.link, runs });
        }
        paper
    }
}

impl TryFrom<Paper> for List {
    type Error = &'static str;
    fn try_from(paper: Paper) -> Result<List, Self::Error> {
        let count = paper.bytes.len();
        if !paper.hashes.is_ascii() || paper.hashes.len() != count * MARK || [paper.packed.len(), paper.pack.len(), paper.gap.len()] != [count; 3] { return Err("rows of different length"); }
        let (mut last, mut ends, mut pieces) = (0i64, vec![0i64; paper.packs.len()], Vec::with_capacity(count));
        for i in 0..count {
            last = last.checked_add(paper.pack[i]).ok_or("pack")?;
            let end = usize::try_from(last).ok().and_then(|p| ends.get_mut(p)).ok_or("pack")?;
            let offset = end.checked_add(paper.gap[i]).filter(|o| *o >= 0).ok_or("place")?;
            *end = offset.checked_add(paper.packed[i] as i64).ok_or("place")?;
            pieces.push(Piece { hash: paper.hashes[i * MARK..(i + 1) * MARK].into(), bytes: paper.bytes[i], pack: last as u32, offset: offset as u64, packed: paper.packed[i] });
        }
        let mut files = Vec::with_capacity(paper.files.len());
        for entry in paper.files {
            let mut own = vec![];
            for (first, many) in entry.runs {
                let end = first.checked_add(many).filter(|e| *e as usize <= count).ok_or("piece")?;
                own.extend(first..end);
            }
            files.push(Item { path: entry.path, program: entry.program, link: entry.link, pieces: own });
        }
        Ok(List { packs: paper.packs, pieces, files })
    }
}

/// Letters of the hash of a piece: 128 bits. Lists are signed, so nobody can choose pieces that share one.
pub const MARK: usize = 32;
pub fn mark(piece: &[u8]) -> String { hash(piece)[..MARK].into() }
pub fn hash(data: &[u8]) -> String { blake3::hash(data).to_hex().to_string() }

/// One key or more, with room between them. A feed counts when any one of them signed it, so a spare key that lies in a safe
/// place can take over from one that was stolen or lost.
pub fn open_keys(text: &str) -> Result<Vec<VerifyingKey>, Trouble> {
    let keys: Option<Vec<_>> = text.split_whitespace().map(|key| BASE64.decode(key).ok().and_then(|raw| <[u8; 32]>::try_from(raw).ok()).and_then(|raw| VerifyingKey::from_bytes(&raw).ok())).collect();
    keys.filter(|k| !k.is_empty()).ok_or_else(|| Trouble::unsigned("this launcher was built without a valid key"))
}

/// Signs and checks the exact bytes. Nothing depends on writing the JSON the same way twice.
pub fn open(envelope: &Envelope, keys: &[VerifyingKey]) -> Result<Feed, Trouble> {
    let payload = BASE64.decode(&envelope.payload).map_err(Trouble::unsigned)?;
    let signature = BASE64.decode(&envelope.signature).ok().and_then(|raw| Signature::from_slice(&raw).ok())
        .ok_or_else(|| Trouble::unsigned("signature unreadable"))?;
    if !keys.iter().any(|key| key.verify_strict(&payload, &signature).is_ok()) { return Err(Trouble::unsigned("signed with none of our keys")); }
    let feed: Feed = serde_json::from_slice(&payload).map_err(Trouble::unsigned)?;
    for release in feed.games.values().chain(feed.launchers.values()) {
        if release.build == 0 || !plain_name(&release.list) || release.hash.len() != 64 || !safe_path(&release.run) {
            return Err(Trouble::unsigned("a release in the feed is incomplete"));
        }
    }
    Ok(feed)
}

pub fn read_list(packed: &[u8], release: &Release) -> Result<List, Trouble> {
    if hash(packed) != release.hash { return Err(Trouble::spoiled(format!("{} does not match the feed", release.list))); }
    let list: List = serde_json::from_slice(&unpack(packed, LIST_LIMIT)?).map_err(Trouble::spoiled)?;
    list.check(release)?;
    Ok(list)
}

pub fn unpack(packed: &[u8], limit: u64) -> Result<Vec<u8>, Trouble> {
    let mut out = Vec::new();
    ruzstd::decoding::StreamingDecoder::new(packed).map_err(Trouble::spoiled)?
        .take(limit + 1).read_to_end(&mut out).map_err(Trouble::spoiled)?;
    if out.len() as u64 > limit { return Err(Trouble::spoiled("larger than allowed")); }
    Ok(out)
}

/// A name in the feed: one flat file, no folders.
pub fn plain_name(name: &str) -> bool {
    !name.is_empty() && name.len() <= 120 && !name.starts_with('.') &&
        name.bytes().all(|c| c.is_ascii_alphanumeric() || b"-_.".contains(&c))
}

/// A path that stays inside its folder and means the same on both systems.
pub fn safe_path(path: &str) -> bool {
    !path.is_empty() && path.len() <= 400 && path.is_ascii() && path.split('/').all(|part| {
        let stem = part.split('.').next().unwrap_or("").trim_end().to_ascii_uppercase();
        let device = matches!(stem.as_str(), "CON" | "CONIN$" | "CONOUT$" | "PRN" | "AUX" | "NUL") ||
            stem.len() == 4 && (stem.starts_with("COM") || stem.starts_with("LPT")) && stem.as_bytes()[3].is_ascii_digit();
        !part.is_empty() && part != "." && part != ".." && !device && !part.ends_with(['.', ' ']) &&
            !part.chars().any(|c| c.is_control() || "\\:*?\"<>|".contains(c))
    })
}

/// A link may climb, but not out of the build.
fn safe_link(item: &str, target: &str) -> bool {
    let mut depth = item.split('/').count() as i32 - 1;
    !target.is_empty() && !target.starts_with('/') && !target.contains('\\') && target.split('/').all(|part| {
        match part { ".." => depth -= 1, "" | "." => {} _ => depth += 1 }
        depth >= 0
    })
}

impl List {
    fn check(&self, release: &Release) -> Result<(), Trouble> {
        let bad = |what: &str| Err(Trouble::spoiled(format!("the list of files is wrong: {what}")));
        if !self.packs.iter().all(|p| plain_name(&p.name)) { return bad("pack"); }
        for piece in &self.pieces {
            let Some(pack) = self.packs.get(piece.pack as usize) else { return bad("piece without pack") };
            if piece.hash.len() != MARK || piece.bytes > PIECE_LIMIT || piece.packed > PIECE_LIMIT + 65536 || piece.packed == 0 ||
                piece.offset.checked_add(piece.packed as u64).is_none_or(|end| end > pack.bytes) { return bad("piece"); }
        }
        let mut names = HashSet::new();
        for item in &self.files {
            if !safe_path(&item.path) || !names.insert(item.path.to_lowercase()) { return bad(&item.path); }
            if item.pieces.iter().any(|&i| i as usize >= self.pieces.len()) { return bad(&item.path); }
            if let Some(target) = &item.link { if !safe_link(&item.path, target) || !item.pieces.is_empty() { return bad(&item.path); } }
        }
        // Nothing may be written through a link.
        let links: HashSet<String> = self.files.iter().filter(|f| f.link.is_some()).map(|f| f.path.to_lowercase()).collect();
        for item in &self.files {
            let path = item.path.to_lowercase();
            if path.match_indices('/').any(|(at, _)| links.contains(&path[..at]) || names.contains(&path[..at])) { return bad(&item.path); }
        }
        if !self.files.iter().any(|f| f.path == release.run && f.link.is_none()) { return bad("no program"); }
        if self.files.iter().map(|f| self.size(f)).sum::<u64>() != release.bytes { return bad("size"); }
        Ok(())
    }
    pub fn size(&self, item: &Item) -> u64 { item.pieces.iter().map(|&i| self.pieces[i as usize].bytes as u64).sum() }
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn a_list_survives_the_paper() {
        let piece = |n: u8, pack, offset| Piece { hash: mark(&[n]), bytes: n as u32 + 1, pack, offset, packed: 10 };
        let list = List { packs: vec![Pack { name: "a".into(), bytes: 99 }, Pack { name: "b".into(), bytes: 99 }],
            pieces: vec![piece(1, 1, 30), piece(2, 1, 40), piece(3, 0, 5), piece(4, 1, 0)],
            files: vec![Item { path: "x".into(), program: true, link: None, pieces: vec![0, 1, 2, 0, 3] }, Item { path: "y".into(), program: false, link: Some("x".into()), pieces: vec![] }] };
        let text = serde_json::to_string(&list).unwrap();
        assert_eq!(serde_json::from_str::<List>(&text).unwrap(), list);
        for (from, to) in [("\"packed\":[10,", "\"packed\":["), ("\"pack\":[1,", "\"pack\":[9,"), ("\"gap\":[30", "\"gap\":[-30"), ("[0,3]", "[0,4000000000]"), ("[0,3]", "[4294967295,3]")] {
            assert!(text.contains(from), "{from} in {text}");
            assert!(serde_json::from_str::<List>(&text.replace(from, to)).is_err(), "{to}");
        }
    }
    #[test]
    fn paths_stay_inside() {
        for good in ["Heliopause.exe", "Heliopause_Data/Managed/a b.dll", "a/b.c/d", "Console/x"] { assert!(safe_path(good), "{good}"); }
        for bad in ["", "/a", "a//b", "../a", "a/../b", "a\\b", "C:/x", "a/nul", "a/COM1.txt", "nul .txt", "CONIN$", "COM\u{b9}", "e\u{301}", "a.", "a /b", "a\nb"] { assert!(!safe_path(bad), "{bad}"); }
        assert!(safe_link("A/F/Current", "Versions/A") && safe_link("A/F/x", "../y"));
        assert!(!safe_link("A/x", "../../y") && !safe_link("A/x", "/etc") && !safe_link("x", ".."));
        assert!(plain_name("pack-12ab.bin") && !plain_name("a/b") && !plain_name("..") && !plain_name(""));
    }
}

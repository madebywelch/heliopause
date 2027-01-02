//! Makes a release from finished builds and puts it on a shelf: into a folder, or into the bucket the testers load from.
//!   publish new-key                          a new key and its public half, two lines
//!   publish public            < key          the public half
//!   publish feed OPTIONS      < keys         adds a release. The first line is the signing key, for a bucket its id and secret follow
//!   With feed --signer PROGRAM the first line is the public key. PROGRAM reads the payload and returns one base64 signature.
//!   publish check FOLDER PUBLIC_KEY          reads a whole feed again, as a launcher would
//!   publish look ADDRESS PUBLIC_KEY BOOK     asks the public address for a feed, a list and a piece, as a launcher would, and
//!                                            for the files new testers click. They have to be the ones that were published
//!   publish icons FOLDER                     draws the icons
//!   publish pictures FOLDER                  draws the window in every state, to look at
use base64::{engine::general_purpose::STANDARD as BASE64, Engine};
use ed25519_dalek::{Signer, SigningKey};
use launcher::{feed::*, net::{now, Net}, shelf::{all, Bucket, Rule, Shelf, Thing}, store::write_whole, trouble::size, LAUNCHER};
use serde::{Deserialize, Serialize};
use std::{collections::{BTreeMap, HashMap, HashSet}, fs, io::{Read, Write}, path::{Path, PathBuf}, process::exit, time::{Duration, Instant}};

/// Small enough that a cache on the way takes a whole one along for a single piece, and that clearing away finds empty ones.
const PACK: usize = 8 * 1024 * 1024;
/// Somebody who starts a download today can still finish it in two weeks.
const KEPT: u64 = 14 * 86400;
type Fault = Box<dyn std::error::Error + Send + Sync>;
type Done<T> = Result<T, Fault>;
fn stop<T>(text: impl Into<String>) -> Done<T> { Err(text.into().into()) }

fn main() {
    let words: Vec<String> = std::env::args().skip(1).collect();
    let word = |i: usize| words.get(i).map(String::as_str).unwrap_or("");
    let result = match word(0) {
        "new-key" => { let mut seed = [0; 32]; getrandom::fill(&mut seed).unwrap(); println!("{}\n{}", BASE64.encode(seed), public(&SigningKey::from_bytes(&seed))); Ok(()) }
        "public" => keys().and_then(|k| k.signing()).map(|k| println!("{}", public(&k))),
        "feed" => write(&words[1..]),
        "look" => look(word(1), word(2), word(3)),
        "check" => check(Path::new(word(1)), word(2)),
        "icons" => icons(Path::new(word(1))),
        #[cfg(feature = "launcher")]
        "pictures" => pictures(Path::new(word(1))),
        #[cfg(not(feature = "launcher"))]
        "pictures" => stop("Build with the launcher feature to draw pictures."),
        _ => stop("Use: publish new-key | public | feed | check | look | icons | pictures. See Tools/Launcher/README.md"),
    };
    if let Err(fault) = result { eprintln!("Stopped: {fault}"); exit(1); }
}

fn public(key: &SigningKey) -> String { BASE64.encode(key.verifying_key().to_bytes()) }
/// Keys arrive through the standard input, so that they never stand in a list of running programs.
struct Keys(Vec<String>);
fn keys() -> Done<Keys> {
    let mut text = String::new();
    std::io::stdin().take(2000).read_to_string(&mut text)?;
    Ok(Keys(text.lines().map(|l| l.trim().to_string()).collect()))
}
impl Keys {
    fn line(&self, i: usize) -> &str { self.0.get(i).map(String::as_str).unwrap_or("") }
    fn signing(&self) -> Done<SigningKey> {
        let Ok(seed) = <[u8; 32]>::try_from(BASE64.decode(self.line(0)).unwrap_or_default()) else { return stop("No usable key arrived.") };
        Ok(SigningKey::from_bytes(&seed))
    }
}

/// Cuts where the content says so, not at fixed places. Something that grows in the middle of a file then only changes the
/// pieces around it. About 64 kilobytes each, a quarter at least, four times that at most. Up to the usual size a cut is
/// harder to find and beyond it easier, so most pieces come out near it (FastCDC).
/// Measured on eight real builds: smaller pieces save nothing more, because each one costs a line in the list.
fn cuts(data: &[u8]) -> Vec<usize> {
    static GEAR: std::sync::LazyLock<Vec<u64>> = std::sync::LazyLock::new(|| (0..256u32).map(|i| u64::from_le_bytes(blake3::hash(&i.to_le_bytes()).as_bytes()[..8].try_into().unwrap())).collect());
    let gear = &*GEAR;
    let (hard, easy) = (!0u64 << (64 - 18), !0u64 << (64 - 14));
    let (least, usual, most) = (16 * 1024, 64 * 1024, PIECE_LIMIT as usize);
    let (mut out, mut from) = (Vec::new(), 0);
    while from < data.len() {
        let end = (from + most).min(data.len());
        let (mut at, mut roll) = ((from + least).min(end), 0u64);
        while at < end {
            roll = (roll << 1).wrapping_add(gear[data[at] as usize]);
            at += 1;
            if roll & (if at - from < usual { hard } else { easy }) == 0 { break; }
        }
        out.push(at);
        from = at;
    }
    out
}

struct Part { id: String, offset: u64, bytes: usize }

/// Keep only the index between scanning and compression, even for a single large asset.
fn scan(path: &Path) -> Done<(Vec<Part>, bool)> {
    const WINDOW: usize = 4 * PIECE_LIMIT as usize;
    let mut file = fs::File::open(path)?;
    let size = file.metadata()?.len();
    let mut data = Vec::new();
    let mut parts = Vec::new();
    let mut offset = 0;
    let mut runs = false;
    loop {
        let carried = data.len();
        data.resize((size - offset).min(WINDOW as u64) as usize, 0);
        file.read_exact(&mut data[carried..])?;
        if offset == 0 { runs = program(path, &data); }
        let last = offset + data.len() as u64 == size;
        let mut from = 0;
        for to in cuts(&data) {
            // The end of a window can force a cut. Reconsider its last piece with more input.
            if !last && to == data.len() { break; }
            parts.push(Part { id: mark(&data[from..to]), offset: offset + from as u64, bytes: to - from });
            from = to;
        }
        if last { return Ok((parts, runs)); }
        data.drain(..from);
        offset += from as u64;
    }
}

/// Where a piece lies: the pack (or the piece, inside of one), begin, length there, length unpacked.
type Place = (String, u64, u32, u32);
struct Feeder<'a> { shelf: &'a Shelf, pending: Option<Vec<(String, Vec<u8>)>>, known: HashMap<String, Place>, sizes: HashMap<String, u64>, fresh: u64, names: Vec<String>, sent: HashSet<String> }
impl Feeder<'_> {
    fn finish_pack(&mut self, data: Vec<u8>, inside: Vec<Place>, named: &mut Vec<(String, Vec<u8>)>) -> Done<()> {
        let name = pack_name(&data);
        self.fresh += data.len() as u64;
        self.sizes.insert(name.clone(), data.len() as u64);
        for (id, at, packed, bytes) in inside { self.known.insert(id, (name.clone(), at, packed, bytes)); }
        self.sent.insert(name.clone());
        if let Some(pending) = &mut self.pending {
            // Only write after verifying the external signature.
            pending.push((name, data));
        } else {
            named.push((name, data));
            if named.len() == 6 {
                all(6, named, |(name, data)| self.shelf.put(name, data, Rule::Forever))?;
                named.clear();
            }
        }
        Ok(())
    }

    /// Cuts, packs and sends what is new, and writes the list of all files.
    fn release(&mut self, build: u32, root: &Path, only: Option<&str>, run: &str, notes: Vec<String>) -> Done<Release> {
        let hands = std::thread::available_parallelism().map_or(4, |n| n.get());
        let mut found = Vec::new();
        // The Windows launcher is a single file installed under a fixed name.
        let single = root.is_file();
        if single { found.push((run.to_owned(), None)); }
        else { walk(root, "", &mut found)?; }
        found.retain(|(path, _)| only.is_none_or(|o| path == o || path.starts_with(&format!("{o}/"))) && !left_out(path));
        found.sort();
        if let Some((path, _)) = found.iter().find(|(path, _)| !safe_path(path)) { return stop(format!("{path} is a name that does not work on every system.")); }
        let files = all(hands, &found, |(path, link)| {
            let full = if single { root.to_owned() } else { root.join(path) };
            let (parts, runs) = if link.is_some() { (Vec::new(), false) } else { scan(&full)? };
            Ok((full, parts, runs))
        })?;

        let mut taken = HashSet::new();
        let new: Vec<_> = files.iter().flat_map(|(path, parts, _)| parts.iter().map(move |part| (path, part)))
            .filter(|(_, part)| !self.known.contains_key(&part.id) && taken.insert(&part.id)).collect();
        let (mut data, mut inside) = (Vec::new(), Vec::new());
        let mut named = Vec::new();
        // all returns results in input order. Neither batch boundaries nor worker count end a pack.
        for batch in new.chunks(128) {
            let packed = all(hands, batch, |(path, part)| {
                use std::os::unix::fs::FileExt;
                let mut source = vec![0; part.bytes];
                fs::File::open(path)?.read_exact_at(&mut source, part.offset)?;
                let packed = zstd::bulk::compress(&source, 19)?;
                // Launcher readback also checks that the source still matches the scan.
                if !unpack(&packed, PIECE_LIMIT as u64).is_ok_and(|p| mark(&p) == part.id) { return stop("A piece cannot be read back or changed during packing."); }
                Ok(packed)
            })?;
            for ((_, part), packed) in batch.iter().zip(packed) {
                if data.len() + packed.len() > PACK {
                    self.finish_pack(std::mem::take(&mut data), std::mem::take(&mut inside), &mut named)?;
                }
                inside.push((part.id.clone(), data.len() as u64, packed.len() as u32, part.bytes as u32));
                data.extend_from_slice(&packed);
            }
        }
        if !data.is_empty() { self.finish_pack(data, inside, &mut named)?; }
        all(6, &named, |(name, data)| self.shelf.put(name, data, Rule::Forever))?;

        let mut list = List::default();
        let (mut packs, mut pieces) = (HashMap::new(), HashMap::new());
        for ((path, link), (_, parts, program)) in found.into_iter().zip(files) {
            let mut own = Vec::new();
            for Part { id, .. } in parts {
                let next = list.pieces.len() as u32;
                let index = *pieces.entry(id.clone()).or_insert(next);
                if index == next {
                    let (pack, offset, packed, bytes) = self.known[&id].clone();
                    let count = list.packs.len() as u32;
                    let at = *packs.entry(pack.clone()).or_insert(count);
                    if at == count { list.packs.push(Pack { bytes: self.sizes[&pack], name: pack }); }
                    list.pieces.push(Piece { hash: id, bytes, pack: at, offset, packed });
                }
                own.push(index);
            }
            list.files.push(Item { path, program, link, pieces: own });
        }
        let bytes = list.files.iter().map(|f| list.size(f)).sum();
        let load = list.pieces.iter().map(|p| p.packed as u64).sum();
        let packed = zstd::encode_all(serde_json::to_vec(&list)?.as_slice(), 19)?;
        let hash = hash(&packed);
        let release = Release { build, list: format!("list-{}.zst", &hash[..32]), hash, bytes, load, run: run.into(), notes };
        read_list(&packed, &release).map_err(|t| t.detail)?;
        self.fresh += packed.len() as u64;
        if let Some(pending) = &mut self.pending { pending.push((release.list.clone(), packed)); }
        else { self.shelf.put(&release.list, &packed, Rule::Forever)?; }
        self.names.push(release.list.clone());
        self.names.extend(list.packs.into_iter().map(|p| p.name));
        Ok(release)
    }
}

fn pack_name(data: &[u8]) -> String { format!("pack-{}.bin", &hash(data)[..32]) }

fn walk(root: &Path, below: &str, out: &mut Vec<(String, Option<String>)>) -> Done<()> {
    for entry in fs::read_dir(root.join(below))? {
        let entry = entry?;
        let Ok(name) = entry.file_name().into_string() else { return stop("A file has a name that cannot be read.") };
        let path = if below.is_empty() { name } else { format!("{below}/{name}") };
        let kind = entry.file_type()?;
        if kind.is_symlink() { out.push((path, Some(fs::read_link(entry.path())?.to_string_lossy().into_owned()))); }
        else if kind.is_dir() { walk(root, &path, out)?; }
        else { out.push((path, None)); }
    }
    Ok(())
}
/// Unity writes these for the developer only, and says so in their names.
fn left_out(path: &str) -> bool {
    path.split('/').any(|p| p == ".DS_Store" || p.contains("DoNotShip") || p.contains("DontShipItWithYourGame")) || path.ends_with(".pdb")
}
fn program(path: &Path, data: &[u8]) -> bool {
    use std::os::unix::fs::PermissionsExt;
    fs::metadata(path).is_ok_and(|m| m.permissions().mode() & 0o111 != 0) && !data.starts_with(b"MZ")
}

/// The lines of the build in Changes.txt. A build with one or two is filled up to three from the builds before it.
fn notes(text: &str, build: u32) -> Done<Vec<String>> {
    let mut builds: Vec<(u32, Vec<String>)> = Vec::new();
    for line in text.lines().map(str::trim).filter(|l| !l.is_empty()) {
        if let Some(note) = line.strip_prefix("- ") { if let Some(last) = builds.last_mut() { last.1.push(note.into()); } }
        else if let Ok(number) = line.parse() { builds.push((number, vec![])); }
    }
    if !builds.iter().any(|b| b.0 == build && !b.1.is_empty()) { return stop(format!("The list of changes has no lines for build {build:04}.")); }
    builds.retain(|b| b.0 <= build);
    builds.sort_by_key(|b| std::cmp::Reverse(b.0));
    let mut lines: Vec<String> = Vec::new();
    for (number, more) in builds { let room = if number == build { 40 } else { 3usize.saturating_sub(lines.len()) }; lines.extend(more.into_iter().take(room)); }
    if let Some(bad) = lines.iter().find(|l| l.chars().count() > 160 || l.chars().any(char::is_control)) { return stop(format!("This line is too long or not plain: {bad}")); }
    Ok(lines)
}

/// The changes are written on a Mac. The key next to the space bar has another name on Windows.
fn windows_words(line: &str) -> String {
    line.split(' ').map(|w| { let bare = w.trim_end_matches([',', '.', ':', ')']); match bare { "Option" => format!("Alt{}", &w[6..]), "Command" => format!("Ctrl{}", &w[7..]), _ => w.into() } }).collect::<Vec<_>>().join(" ")
}

/// The number of a Windows build stands in its program code as "Build 0073".
fn windows_number(folder: &Path) -> Done<Option<u32>> {
    let mut found = Vec::new();
    walk(folder, "", &mut found)?;
    let mut numbers = HashSet::new();
    for (path, _) in found.iter().filter(|(p, _)| p.contains("_Data/Managed/") && p.ends_with(".dll") || p.ends_with("global-metadata.dat")) {
        let data = fs::read(folder.join(path))?;
        for step in [1, 2] {
            let word: Vec<u8> = b"Build ".iter().flat_map(|&c| if step == 1 { vec![c] } else { vec![c, 0] }).collect();
            for at in data.windows(word.len()).enumerate().filter(|(_, w)| *w == word.as_slice()).map(|(i, _)| i + word.len()) {
                let digits: String = (0..4).filter_map(|i| data.get(at + i * step)).map(|&c| c as char).collect();
                if digits.len() == 4 && digits.chars().all(|c| c.is_ascii_digit()) { numbers.insert(digits.parse::<u32>()?); }
            }
        }
    }
    if numbers.len() > 1 { return stop("The Windows build names more than one build number. Give the right one with --build."); }
    Ok(numbers.into_iter().next())
}

fn mac_build(app: &Path) -> Done<(u32, String)> {
    let info = plist::Value::from_file(app.join("Contents/Info.plist"))?;
    let field = |name: &str| info.as_dictionary().and_then(|d| d.get(name)).ok_or_else(|| format!("Missing {name} in Info.plist"));
    let number = match field("CFBundleVersion")? {
        plist::Value::String(s) => s.parse()?,
        value => value.as_unsigned_integer().ok_or("Invalid CFBundleVersion")?.try_into()?,
    };
    let run = field("CFBundleExecutable")?.as_string().ok_or("Invalid CFBundleExecutable")?;
    #[cfg(target_os = "macos")]
    {
        let out = std::process::Command::new("/usr/bin/codesign").args(["--verify", "--deep", "--strict"]).arg(app).output()?;
        if !out.status.success() { return stop(format!("codesign: {}", String::from_utf8_lossy(&out.stderr).trim())); }
    }
    #[cfg(not(target_os = "macos"))]
    eprintln!("Using the signature verification performed on the Mac that built the app.");
    Ok((number, run.to_owned()))
}

fn mac_zip(app: &Path) -> Done<Vec<u8>> {
    use std::{io::Cursor, os::unix::fs::PermissionsExt};
    use zip::{write::SimpleFileOptions, ZipWriter};
    fn add(zip: &mut ZipWriter<Cursor<Vec<u8>>>, path: &Path, root: &Path) -> Done<()> {
        let name = path.strip_prefix(root)?.to_str().ok_or("Unreadable bundle path")?;
        let meta = path.symlink_metadata()?;
        let options = SimpleFileOptions::default().unix_permissions(meta.permissions().mode());
        if meta.is_symlink() {
            zip.add_symlink(name, fs::read_link(path)?.to_str().ok_or("Unreadable link target")?, options)?;
        } else if meta.is_dir() {
            zip.add_directory(name, options)?;
            let mut entries = fs::read_dir(path)?.collect::<Result<Vec<_>, _>>()?;
            entries.sort_by_key(|e| e.file_name());
            for entry in entries { add(zip, &entry.path(), root)?; }
        } else if meta.is_file() {
            zip.start_file(name, options)?;
            std::io::copy(&mut fs::File::open(path)?, zip)?;
        } else { return stop(format!("Unsupported bundle entry: {name}")); }
        Ok(())
    }
    let mut zip = ZipWriter::new(Cursor::new(Vec::new()));
    add(&mut zip, app, app.parent().ok_or("Expected a launcher bundle")?)?;
    Ok(zip.finish()?.into_inner())
}

fn external_signature(program: &Path, payload: Vec<u8>, timeout: Duration) -> Done<String> {
    use std::{os::unix::process::CommandExt, process::{Command, Stdio}, thread};
    let mut child = Command::new(program).process_group(0).stdin(Stdio::piped()).stdout(Stdio::piped())
        .stderr(Stdio::null()).spawn().map_err(|e| format!("Cannot start signer: {e}"))?;
    let mut input = child.stdin.take().unwrap();
    let output = child.stdout.take().unwrap();
    // The deadline includes a signer that never reads its input or leaves a pipe open.
    let start = Instant::now();
    let exchange = thread::spawn(move || -> std::io::Result<String> {
        input.write_all(&payload)?;
        drop(input);
        let mut line = String::new();
        output.take(91).read_to_string(&mut line)?;
        Ok(line)
    });
    loop {
        if exchange.is_finished() {
            if let Some(status) = child.try_wait()? {
                if !status.success() { return stop(format!("Signer failed: {status}")); }
                let line = exchange.join().unwrap().map_err(|e| format!("Signer pipe failed: {e}"))?;
                let signature = line.strip_suffix("\r\n").or_else(|| line.strip_suffix('\n')).unwrap_or(&line);
                if signature.len() != 88 { return stop("Signer must return one base64 Ed25519 signature."); }
                return Ok(signature.into());
            }
        }
        if start.elapsed() >= timeout {
            // The unreaped child owns this process group, including any helper holding the pipes.
            unsafe { libc::killpg(child.id() as i32, libc::SIGKILL); }
            child.wait()?;
            return stop(format!("Signer timed out after {} seconds.", timeout.as_secs()));
        }
        thread::sleep(Duration::from_millis(10));
    }
}

/// Refuses a launcher that testers could never replace again: made for tests, with another key, or without an address.
fn proven(program: &Path, public: &str) -> Done<()> {
    let data = fs::read(program)?;
    let has = |text: &str| data.windows(text.len()).any(|w| w == text.as_bytes());
    let name = program.display();
    if has("HELIOPAUSE LAUNCHER ") && !has(&format!("HELIOPAUSE LAUNCHER {LAUNCHER} REAL;")) { return stop(format!("{name} is another version or made for tests.")); }
    if !has(&format!("HELIOPAUSE LAUNCHER {LAUNCHER} REAL;")) { return stop(format!("{name} is not a launcher.")); }
    if !has(public) { return stop(format!("{name} was built for another key. It could never update again.")); }
    if !has("https://") { return stop(format!("{name} was built without an address.")); }
    Ok(())
}

fn write(words: &[String]) -> Done<()> {
    let mut given: BTreeMap<&str, &str> = BTreeMap::new();
    for pair in words.chunks(2) {
        let [name, value] = pair else { return stop("Every option needs a value.") };
        if !["--signer", "--out", "--store", "--mac", "--windows", "--changes", "--build", "--launcher-mac", "--launcher-windows", "--needs", "--sample", "--place", "--book", "--anew", "--again"].contains(&name.as_str()) { return stop(format!("Unknown option {name}")); }
        given.insert(name, value);
    }
    let path = |name: &str| given.get(name).map(PathBuf::from);
    let begin = Instant::now();
    let keys = keys()?;
    enum Signing { Local(SigningKey), External(PathBuf) }
    let (signing, public) = match path("--signer") {
        Some(program) => (Signing::External(program), keys.line(0).to_owned()),
        None => { let key = keys.signing()?; let public = public(&key); (Signing::Local(key), public) }
    };
    let external = matches!(signing, Signing::External(_));
    let shelf = match (path("--out"), given.get("--store")) {
        (Some(out), None) => Shelf::Folder(out),
        (None, Some(address)) => Shelf::Bucket(Bucket::new(address, keys.line(1), keys.line(2))?),
        _ => return stop("Name the place with --out FOLDER or with --store ADDRESS."),
    };

    let verify = open_keys(&public).ok().filter(|keys| keys.len() == 1).ok_or("Expected one base64 Ed25519 public key.")?;
    let present = match &shelf {
        Shelf::Folder(dir) if external && !dir.try_exists()? => Vec::new(),
        _ => shelf.list()?,
    };
    let there: HashMap<String, Thing> = present.into_iter().map(|t| (t.name.clone(), t)).collect();
    let before = shelf.get(FEED)?;
    let anew = given.contains_key("--anew");
    let old = match &before {
        Some((data, _)) => match serde_json::from_slice(data).map_err(|e| e.to_string()).and_then(|e| open(&e, &verify).map_err(|t| t.detail)) {
            Ok(feed) => Some(feed),
            Err(_) if anew => None,
            Err(why) => return stop(format!("{FEED}: {why}. Was this feed made with another key? {ANEW}")),
        },
        None => None,
    };
    let book = path("--book");
    let mut known = Book::default();
    if let Some(path) = &book {
        match fs::read(path) {
            Ok(data) => known = serde_json::from_slice(&data)?,
            Err(e) if e.kind() == std::io::ErrorKind::NotFound => if old.is_some() && !anew { return stop(format!("The store holds a feed, but this Mac has never published one: {} is missing. {ANEW}", path.display())); },
            Err(e) => return Err(e.into()),
        }
        if !anew { known.compare(old.as_ref().map_or(0, |f| f.serial), |name| Ok(shelf.get(name)?.map(|f| f.0)))?; }
    }

    let mut feeder = Feeder { shelf: &shelf, pending: external.then(Vec::new), known: HashMap::new(), sizes: HashMap::new(), fresh: 0, names: vec![], sent: HashSet::new() };
    let mut kept: HashMap<String, (Release, List)> = HashMap::new();
    for release in old.iter().flat_map(|f| f.games.values().chain(f.launchers.values())) {
        let Some((data, _)) = shelf.get(&release.list)? else { continue };
        match read_list(&data, release) {
            Ok(list) => { kept.insert(release.list.clone(), (release.clone(), list)); }
            Err(trouble) => eprintln!("Not used again: {}", trouble.detail),
        }
    }
    // A pack is used again only if it is the one that was sent: the store still says of it what it said then, or its name fits.
    let packs: BTreeMap<&str, u64> = kept.values().flat_map(|k| &k.1.packs).map(|p| (p.name.as_str(), p.bytes)).collect();
    let fits = all(6, &packs.iter().collect::<Vec<_>>(), |(name, bytes)| {
        let Some(thing) = there.get(**name).filter(|t| t.bytes == **bytes) else { return Ok(false) };
        if book.is_none() || !thing.mark.is_empty() && known.packs.get(**name) == Some(&thing.mark) { return Ok(true); }
        Ok(shelf.get(name)?.is_some_and(|(data, _)| pack_name(&data) == **name))
    })?;
    let spoiled: HashSet<String> = packs.keys().zip(fits).filter(|p| !p.1).map(|p| p.0.to_string()).collect();
    if !spoiled.is_empty() { eprintln!("{} files in the store are gone or were changed by somebody. They are not used again.", spoiled.len()); }
    for (_, list) in kept.values() {
        for piece in &list.pieces {
            let pack = &list.packs[piece.pack as usize];
            if spoiled.contains(&pack.name) { continue; }
            feeder.sizes.insert(pack.name.clone(), pack.bytes);
            feeder.known.entry(piece.hash.clone()).or_insert((pack.name.clone(), piece.offset, piece.packed, piece.bytes));
        }
    }

    let asked = given.get("--build").map(|b| b.parse::<u32>()).transpose()?;
    let empty = Feed { format: 1, serial: 0, needs: 0, games: BTreeMap::new(), launchers: BTreeMap::new(), place: None };
    let mut feed = old.clone().filter(|_| !anew).unwrap_or(empty);
    feed.serial = known.serial.max(old.as_ref().map_or(0, |f| f.serial));
    feed.place = given.get("--place").map(|p| p.to_string());
    if let Some(place) = &feed.place { Net::new(place).map_err(|t| t.detail)?; }
    let mut builds = Vec::new();
    if let Some(app) = path("--mac") {
        let app = app.canonicalize()?;
        let (number, executable) = mac_build(&app)?;
        let name = app.file_name().unwrap().to_string_lossy().into_owned();
        builds.push(("mac", number, app.parent().unwrap().to_path_buf(), Some(name.clone()), format!("{name}/Contents/MacOS/{executable}")));
    }
    if let Some(folder) = path("--windows") {
        let folder = folder.canonicalize()?;
        let Some(number) = windows_number(&folder)?.or(asked) else { return stop("The Windows folder does not say its build number. Give it with --build.") };
        let run = fs::read_dir(&folder)?.flatten().filter_map(|e| e.file_name().into_string().ok())
            .find(|n| n.strip_suffix(".exe").is_some_and(|stem| folder.join(format!("{stem}_Data")).is_dir()));
        let Some(run) = run else { return stop("The Windows folder holds no game: NAME.exe with its folder NAME_Data is missing.") };
        builds.push(("windows", number, folder, None, run));
    }
    if let Some(other) = builds.iter().find(|b| b.1 != asked.unwrap_or(builds[0].1)) { return stop(format!("These builds do not belong together: the one for {} is {:04}.", other.0, other.1)); }
    // Takes a bad build back: a good one from before goes out under the number of the bad one. Launchers refuse a lower number,
    // but take the same number with other files, and the next real build follows as always.
    let again = given.get("--again").map(|b| b.parse::<u32>()).transpose()?;
    if again.is_some() && builds.is_empty() { return stop("--again needs the good build: --mac or --windows."); }
    if let Some(bad) = again { if let Some(b) = builds.iter().find(|b| b.1 >= bad) { return stop(format!("Build {:04} cannot take the place of {bad:04}. Only an older one can.", b.1)); } }
    let Some(changes) = path("--changes") else { return stop("Name the list of changes with --changes.") };
    let text = fs::read_to_string(changes)?;
    for (system, own, root, only, run) in builds {
        let build = again.unwrap_or(own);
        if old.as_ref().and_then(|f| f.games.get(system)).is_some_and(|r| r.build > build) { return stop(format!("Build {build:04} for {system} is older than the one in the feed.")); }
        let before = feeder.fresh;
        let mut lines = notes(&text, own)?;
        if again.is_some() { lines.insert(0, format!("This is build {own:04} again")); }
        if system == "windows" { for line in &mut lines { *line = windows_words(line); } }
        let release = feeder.release(build, &root, only.as_deref(), &run, lines)?;
        println!("{system} {build:04}: {} on the disk, {} for a first install, {} new in this feed", size(release.bytes), size(release.load), size(feeder.fresh - before));
        feed.games.insert(system.into(), release);
    }
    let sample = given.contains_key("--sample");
    // What a tester clicks on a web page. These two are replaced, everything else only ever grows.
    let mut doors: Vec<(&str, Vec<u8>)> = vec![];
    if let Some(app) = path("--launcher-mac") {
        let app = app.canonicalize()?;
        let name = app.file_name().unwrap().to_string_lossy().into_owned();
        let run = format!("{name}/Contents/MacOS/Heliopause");
        if !sample { proven(&app.parent().unwrap().join(&run), &public)?; }
        let release = feeder.release(asked.filter(|_| sample).unwrap_or(LAUNCHER), app.parent().unwrap(), Some(&name), &run, vec![])?;
        feed.launchers.insert("mac".into(), release);
        doors.push(("Heliopause-Mac.zip", mac_zip(&app)?));
    }
    if let Some(program) = path("--launcher-windows") {
        if !sample { proven(&program, &public)?; }
        let release = feeder.release(asked.filter(|_| sample).unwrap_or(LAUNCHER), &program, None, "Heliopause.exe", vec![])?;
        feed.launchers.insert("windows".into(), release);
        doors.push(("HeliopauseSetup.exe", fs::read(&program)?));
    }
    if feed.games.is_empty() && feed.launchers.is_empty() { return stop("Nothing to publish: give --mac, --windows or a launcher."); }
    if let Some(needs) = given.get("--needs") { feed.needs = needs.parse()?; }
    feed.serial = now().max(feed.serial + 1);

    let payload = serde_json::to_vec(&feed)?;
    let encoded = BASE64.encode(&payload);
    let signature = match signing {
        Signing::Local(key) => BASE64.encode(key.sign(&payload).to_bytes()),
        Signing::External(program) => external_signature(&program, payload, Duration::from_secs(30))?,
    };
    let envelope = Envelope { payload: encoded, signature };
    let data = serde_json::to_vec(&envelope)?;
    if data.len() as u64 > FEED_LIMIT { return stop("The feed is too large."); }
    if let Some(pending) = feeder.pending.take() {
        open(&envelope, &verify).map_err(|t| format!("Signer returned an invalid signature or feed: {}", t.detail))?;
        if let Shelf::Folder(dir) = &shelf { fs::create_dir_all(dir)?; }
        all(6, &pending, |(name, data)| shelf.put(name, data, Rule::Forever))?;
    }
    // Everything the new feed names has to be there before anybody can see it.
    let there = shelf.list()?;
    let mut used = feeder.names.clone();
    for release in feed.games.values().chain(feed.launchers.values()).filter(|r| !feeder.names.contains(&r.list)) {
        used.push(release.list.clone());
        used.extend(kept.get(&release.list).ok_or("A list of the feed before is gone.")?.1.packs.iter().map(|p| p.name.clone()));
    }
    used.sort();
    used.dedup();
    if let Some(name) = used.iter().find(|n| spoiled.contains(*n) && !feeder.sent.contains(*n)) { return stop(format!("{name} is not what was sent, and a release that is taken over needs it. {ANEW}")); }
    let names: HashSet<&str> = there.iter().map(|t| t.name.as_str()).collect();
    if let Some(name) = used.iter().find(|n| !names.contains(n.as_str())) { return stop(format!("{name} did not arrive.")); }
    for (name, data) in &doors { shelf.put(name, data, Rule::Fresh)?; }
    // The last step: until here the old release is untouched, and nobody saw anything of the new one.
    shelf.put(FEED, &data, Rule::Swap(before.as_ref().map(|b| b.1.as_str())))?;
    println!("Online after {:.0} s, {} sent", begin.elapsed().as_secs_f64(), size(feeder.fresh));
    if let Some(path) = &book {
        known.serial = feed.serial;
        known.packs = there.iter().filter(|t| used.binary_search(&t.name).is_ok()).map(|t| (t.name.clone(), t.mark.clone())).collect();
        if anew { known.doors.clear(); }
        known.doors.extend(doors.iter().map(|(name, data)| (name.to_string(), hash(data))));
        if let Some(folder) = path.parent() { fs::create_dir_all(folder)?; }
        write_whole(path, &serde_json::to_vec_pretty(&known)?).map_err(|t| t.detail)?;
    }
    // Everything testers get from now on, also what was only taken over.
    for (what, releases) in [("game", &feed.games), ("launcher", &feed.launchers)] {
        for (system, release) in releases { println!("Now for {system}: {what} {:04}{}", release.build, if feeder.names.contains(&release.list) { "" } else { ", as before" }); }
    }

    let mut past: Vec<Past> = shelf.get(PAST)?.and_then(|(data, _)| serde_json::from_slice(&data).ok()).unwrap_or_default();
    past.push(Past { serial: feed.serial, files: used });
    let (count, now) = (past.len(), now());
    let mut at = 0;
    past.retain(|p| { at += 1; at + 3 > count || p.serial + KEPT > now });
    let used: HashSet<&str> = past.iter().flat_map(|p| p.files.iter().map(String::as_str)).collect();
    let gone: Vec<_> = there.iter().filter(|t| t.old && (t.name.starts_with("pack-") || t.name.starts_with("list-")) && !used.contains(t.name.as_str())).collect();
    shelf.put(PAST, &serde_json::to_vec(&past)?, Rule::Fresh)?;
    all(6, &gone, |t| shelf.delete(&t.name))?;
    let (all, less) = (there.iter().map(|t| t.bytes).sum::<u64>(), gone.iter().map(|t| t.bytes).sum::<u64>());
    if !gone.is_empty() { println!("Cleared away {} files nobody needs any more, {}", gone.len(), size(less)); }
    println!("The feed holds {} files, {}", there.len() - gone.len(), size(all - less));
    Ok(())
}

const ANEW: &str = "Look into the store first. If somebody else can write there, make a new key for it. Then publish with --anew yes and every part: --mac, --windows and --launchers. Nothing is taken over from the feed that lies there.";
/// What this Mac remembers of the last release. The store could be changed by anybody who has the key for it, this file not.
#[derive(Default, Serialize, Deserialize)]
#[serde(default)]
struct Book {
    serial: u64,
    /// What the store says about each pack, see `Thing`.
    packs: BTreeMap<String, String>,
    /// Hashes of the files new testers click. Nothing else protects them: they carry no signature of ours.
    doors: BTreeMap<String, String>,
}
impl Book {
    fn compare(&self, serial: u64, get: impl Fn(&str) -> Done<Option<Vec<u8>>>) -> Done<()> {
        if serial < self.serial { return stop(format!("The feed is older than the one this Mac published last. Somebody put an old one there. {ANEW}")); }
        for (name, sum) in &self.doors {
            if get(name)?.map(|data| hash(&data)).as_ref() != Some(sum) { return stop(format!("{name} IS NOT THE FILE YOU PUBLISHED. Tell everybody not to open it. {ANEW}")); }
        }
        Ok(())
    }
}

/// What the releases of the last weeks are made of. Only the one who publishes reads it, to know what can be cleared away.
const PAST: &str = "past.json";
#[derive(Serialize, Deserialize)]
struct Past { serial: u64, files: Vec<String> }

/// The way a launcher goes, once: feed, list, and a piece out of the middle of a pack.
fn look(address: &str, public: &str, book: &str) -> Done<()> {
    let words = |t: launcher::trouble::Trouble| format!("{:?}: {}", t.kind, t.detail);
    let net = Net::new(address).map_err(words)?;
    let feed = open(&net.feed().map_err(words)?, &open_keys(public).map_err(words)?).map_err(words)?;
    for (system, release) in feed.games.iter().chain(&feed.launchers) {
        let list = read_list(&net.whole(&release.list, LIST_LIMIT, 0, Duration::from_secs(60)).map_err(words)?, release).map_err(words)?;
        let piece = &list.pieces[list.pieces.len() / 2];
        let mut data = Vec::new();
        net.part(&list.packs[piece.pack as usize], piece.offset, piece.offset + piece.packed as u64, 0, Duration::from_secs(60)).map_err(words)?.read_to_end(&mut data)?;
        if mark(&unpack(&data, PIECE_LIMIT as u64).map_err(words)?) != piece.hash { return stop("A piece came back changed."); }
        println!("{system} {:04} can be loaded: {} for a first install", release.build, size(release.load));
    }
    if !book.is_empty() {
        let book: Book = serde_json::from_slice(&fs::read(book)?)?;
        book.compare(feed.serial, |name| Ok(Some(net.whole(name, 1 << 28, 0, Duration::from_secs(120)).map_err(words)?)))?;
        for name in book.doors.keys() { println!("{name} is the one that was published"); }
    }
    Ok(())
}

fn check(out: &Path, public: &str) -> Done<()> {
    let key = open_keys(public).map_err(|t| t.detail)?;
    let feed = open(&serde_json::from_slice(&fs::read(out.join(FEED))?)?, &key).map_err(|t| t.detail)?;
    let mut seen = HashSet::new();
    for (system, release) in feed.games.iter().chain(&feed.launchers) {
        let list = read_list(&fs::read(out.join(&release.list))?, release).map_err(|t| t.detail)?;
        let mut packs: HashMap<u32, Vec<u8>> = HashMap::new();
        let mut order: Vec<&Piece> = list.pieces.iter().filter(|p| seen.insert(p.hash.clone())).collect();
        order.sort_by_key(|p| (p.pack, p.offset));
        for piece in order {
            if !packs.contains_key(&piece.pack) { packs.clear(); packs.insert(piece.pack, fs::read(out.join(&list.packs[piece.pack as usize].name))?); }
            let part = packs[&piece.pack].get(piece.offset as usize..piece.offset as usize + piece.packed as usize).ok_or("A pack is too short.")?;
            if mark(&unpack(part, PIECE_LIMIT as u64).map_err(|t| t.detail)?) != piece.hash { return stop(format!("{} is damaged.", list.packs[piece.pack as usize].name)); }
        }
        println!("{system} {:04}: {} files, all whole", release.build, list.files.len());
    }
    let bytes: u64 = fs::read_dir(out)?.flatten().filter_map(|e| e.metadata().ok()).map(|m| m.len()).sum();
    println!("The feed holds {} files, {}", fs::read_dir(out)?.count(), size(bytes));
    std::io::stdout().flush()?;
    Ok(())
}

fn icons(out: &Path) -> Done<()> {
    let set = out.join("Heliopause.iconset");
    fs::create_dir_all(&set)?;
    let root = Path::new(env!("CARGO_MANIFEST_DIR")).join("../..");
    let status = std::process::Command::new("swift").arg(root.join("Tools/Mark/draw.swift")).arg(root).arg(out).status()?;
    if !status.success() { return stop("Could not draw the launcher icons."); }
    let images: Vec<(u32, Vec<u8>)> = [16, 24, 32, 48, 64, 256].into_iter()
        .map(|n| Ok((n, fs::read(out.join(format!("Icon{n}.png")))?))).collect::<Done<_>>()?;
    let mut ico: Vec<u8> = [0u16, 1, images.len() as u16].into_iter().flat_map(u16::to_le_bytes).collect();
    let mut at = 6 + 16 * images.len() as u32;
    for (n, png) in &images {
        ico.extend([*n as u8, *n as u8, 0, 0, 1, 0, 32, 0]);
        ico.extend((png.len() as u32).to_le_bytes());
        ico.extend(at.to_le_bytes());
        at += png.len() as u32;
    }
    for (_, png) in images { ico.extend(png); }
    Ok(fs::write(out.join("heliopause.ico"), ico)?)
}

#[cfg(feature = "launcher")]
fn pictures(out: &Path) -> Done<()> {
    use launcher::{draw::*, trouble::{Kind, Trouble}, view::{Action, Deck, Phase, View}};
    fs::create_dir_all(out)?;
    let lines: Vec<String> = ["Snow stays out of closed shelters and blows in at an open door", "Craters in snow no longer flicker: bare earth walls, snow in patches",
        "The small cursor with Option follows your hand evenly"].map(String::from).to_vec();
    let new = Deck { offered: Some((73, 1_640_000_000)), notes: Some((73, lines.clone())), ..Deck::default() };
    let here = Deck { installed: Some(73), previous: Some(72), notes: Some((73, lines)), ..Deck::default() };
    let load = |done, left| Phase::Loading { done, total: 1_640_000_000, speed: 4_300_000, left };
    let wrong = |deck: &Deck, kind| Deck { trouble: Some(Trouble::new(kind, "")), ..deck.clone() };
    let states: Vec<(&str, Deck)> = vec![
        ("01-first-look", Deck { phase: Phase::Checking, ..Deck::default() }),
        ("02-install", new.clone()),
        ("03-installing", Deck { phase: load(672_000_000, Some(370)), ..new.clone() }),
        ("04-installing-start", Deck { phase: load(9_000_000, None), ..new.clone() }),
        ("04-checking-files", Deck { phase: Phase::Looking(0.4), ..new.clone() }),
        ("05-installed", Deck { previous: None, ..here.clone() }),
        ("06-play", here.clone()),
        ("07-looking-for-a-build", Deck { phase: Phase::Checking, ..here.clone() }),
        ("07-checking-files", Deck { phase: Phase::Looking(0.4), ..here.clone() }),
        ("08-update", Deck { phase: load(672_000_000, Some(80)), ..here.clone() }),
        ("08-update-small", Deck { phase: Phase::Loading { done: 1_240_000, total: 1_960_000, speed: 2_900_000, left: None }, ..here.clone() }),
        ("08-update-many-lines", Deck { phase: load(1_240_000_000, Some(1300)), notes: Some((74, ["Four planets of different size and gravity. On Rime you jump high", "New moon Cinder: no air, craters, and a belt of rocks to land on",
            "Dig into an ore hill: the walls show the ore where it really is", "Your cutter brings up ore by name and grade", "Aim the scanner (3) at rock or a pit wall to name the ore",
            "Crash into an ore body and the hole shows what lies below", "The Dray carries cargo", "Dig, tunnel and pour earth"].map(String::from).into_iter().cycle().take(24).collect())), ..here.clone() }),
        ("08-paused", Deck { phase: Phase::Paused { done: 672_000_000, total: 1_640_000_000 }, paused: true, ..here.clone() }),
        ("08-paused-first", Deck { phase: Phase::Paused { done: 672_000_000, total: 1_640_000_000 }, paused: true, ..new.clone() }),
        ("09-running", Deck { running: true, ..here.clone() }),
        ("10-running-update-waits", Deck { running: true, phase: Phase::Paused { done: 672_000_000, total: 1_640_000_000 }, ..here.clone() }),
        ("11-switching", Deck { phase: Phase::Returning, ..here.clone() }),
        ("11-went-back", Deck { installed: Some(72), previous: Some(73), said: Some("Using build 0072 until the next update.".into()), ..here.clone() }),
        ("12-report-made", Deck { said: Some("Report saved to your desktop. Send it to the person who gave you the game.".into()), ..here.clone() }),
        ("20-offline-first", wrong(&Deck::default(), Kind::Offline)),
        ("21-offline", wrong(&here, Kind::Offline)),
        ("22-no-answer", wrong(&here, Kind::NoAnswer)),
        ("22-login", wrong(&here, Kind::Login)),
        ("22-login-first", wrong(&Deck::default(), Kind::Login)),
        ("23-clock", wrong(&here, Kind::Clock)),
        ("24-disk-full-first", Deck { trouble: Some(Trouble::room(2_340_000_000)), ..new.clone() }),
        ("25-disk-full", Deck { trouble: Some(Trouble::room(2_340_000_000)), ..here.clone() }),
        ("26-held", wrong(&here, Kind::Held)),
        ("27-no-write", wrong(&here, Kind::NoWrite)),
        ("28-damaged", wrong(&here, Kind::Damaged)),
        ("29-blocked", wrong(&here, Kind::Blocked)),
        ("29-refused", wrong(&here, Kind::Refused)),
        ("30-closed-early", wrong(&here, Kind::Closed)),
        ("31-unsigned", wrong(&here, Kind::Unsigned)),
        ("32-line-lost-while-installing", Deck { phase: load(672_000_000, None), ..wrong(&new, Kind::Offline) }),
        ("33-line-lost-while-updating", Deck { phase: load(672_000_000, None), ..wrong(&here, Kind::Offline) }),
        ("40-remove", Deck { leaving: true, ..here.clone() }),
        ("41-removed", Deck { leaving: true, gone: true, ..here }),
    ];
    let mut painter = Painter::new();
    for (name, deck) in states {
        let view = View::of(&deck);
        painter.paint(&view, Hand::default(), 1920, 1200).0.save_png(out.join(format!("{name}.png")))?;
        if name == "06-play" {
            painter.paint(&view, Hand { over: Some(Action::Report), down: false, keyed: Some(Action::Play) }, 960, 600).0.save_png(out.join("06-play-small-keyboard.png"))?;
            painter.paint(&view, Hand::default(), 1440, 900).0.save_png(out.join("06-play-150-percent.png"))?;
        }
    }
    Ok(())
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn scanning_windows_preserves_whole_file_cuts() {
        let file = tempfile::NamedTempFile::new().unwrap();
        let mut data = vec![0; 12 * PIECE_LIMIT as usize + 17];
        blake3::Hasher::new().finalize_xof().fill(&mut data);
        for len in [0, 1, 4 * PIECE_LIMIT as usize, data.len()] {
            let input = &data[..len];
            fs::write(file.path(), input).unwrap();
            let (parts, _) = scan(file.path()).unwrap();
            let ends = cuts(input);
            assert_eq!(parts.len(), ends.len());
            let mut from = 0;
            for (part, to) in parts.iter().zip(ends) {
                assert_eq!(part.offset, from as u64);
                assert_eq!(part.bytes, to - from);
                assert_eq!(part.id, mark(&input[from..to]));
                from = to;
            }
        }
    }

    #[test]
    fn a_change_in_the_middle_costs_little() {
        let mut data: Vec<u8> = Vec::new();
        for i in 0..400_000u32 { data.extend(blake3::hash(&i.to_le_bytes()).as_bytes()); }
        let split = |d: &[u8]| { let mut from = 0; cuts(d).into_iter().map(|to| { let h = hash(&d[from..to]); from = to; h }).collect::<HashSet<_>>() };
        let before = split(&data);
        data.splice(6_000_000..6_000_000, [7u8; 1234]);
        let after = split(&data);
        assert!(before.len() >= 100 && after.difference(&before).count() <= 2, "{} {}", before.len(), after.difference(&before).count());
    }
    #[test]
    fn windows_has_other_keys() { assert_eq!(windows_words("Hold Option, then Command. An Optional Option"), "Hold Alt, then Ctrl. An Optional Alt"); }
    #[test]
    fn notes_come_from_the_changes() {
        let text = "0073\n- a\n- b\n\n0072\n- c\n- d\n\n0071\n- e\n";
        assert_eq!(notes(text, 73).unwrap(), ["a", "b", "c"]);
        assert_eq!(notes(text, 72).unwrap(), ["c", "d", "e"]);
        assert!(notes(text, 74).is_err());
    }
    #[test]
    fn current_build_keeps_its_first_forty_changes() {
        for count in [20, 24, 25, 40, 41] {
            let changes: Vec<_> = (1..=count).map(|i| format!("Change {i}")).collect();
            let text = format!("0074\n- {}\n0073\n- older\n", changes.join("\n- "));
            assert_eq!(notes(&text, 74).unwrap(), changes[..count.min(40)]);
        }
    }
}

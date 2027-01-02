//! Whole packs from a host that knows no ranges, kept for the next part of the same pack.
//! Nothing here vouches for the bytes: whoever asks still checks every piece.
use std::{io::{self, Read}, sync::{atomic::{AtomicU64, Ordering::Relaxed}, Arc, Condvar, Mutex}, time::{Duration, Instant}};

/// Room for all packs that are kept, still coming or still being read. Two of the usual size.
const ROOM: u64 = 16 * 1024 * 1024;

#[derive(Clone, PartialEq)]
pub struct Key { pub base: String, pub name: String, pub bytes: u64 }

/// Its room is free again when the last reader lets go.
pub struct Whole { data: Vec<u8>, bytes: u64, used: Arc<AtomicU64> }
impl Drop for Whole { fn drop(&mut self) { self.used.fetch_sub(self.bytes, Relaxed); } }

/// Without `whole` the pack is still coming.
struct Entry { id: u64, key: Key, whole: Option<Arc<Whole>> }

/// The lock is never held while something loads. The oldest entry comes first.
#[derive(Default)]
pub struct Kept { entries: Mutex<(u64, Vec<Entry>)>, turn: Condvar, used: Arc<AtomicU64> }

pub enum Claim { Mine(Fill), Theirs, NoRoom }

impl Kept {
    /// The pack, if it is here. If it is on its way, this waits for it until `end`. Nobody waits for another pack.
    pub fn find(&self, key: &Key, end: Instant) -> Option<Arc<Whole>> {
        let mut entries = self.entries.lock().unwrap();
        loop {
            let at = entries.1.iter().position(|e| e.key == *key)?;
            if entries.1[at].whole.is_some() {
                let entry = entries.1.remove(at);
                let whole = entry.whole.clone();
                entries.1.push(entry);
                return whole;
            }
            let left = end.checked_duration_since(Instant::now()).filter(|d| !d.is_zero())?;
            entries = self.turn.wait_timeout(entries, left).unwrap().0;
        }
    }

    /// Called once a host has answered with the whole pack.
    pub fn claim(self: &Arc<Self>, key: &Key, patience: Duration) -> Claim {
        let mut entries = self.entries.lock().unwrap();
        if entries.1.iter().any(|e| e.key == *key) { return Claim::Theirs; }
        while self.used.load(Relaxed) + key.bytes > ROOM {
            // Throwing away what somebody still reads would free nothing.
            let Some(old) = entries.1.iter().position(|e| e.whole.as_ref().is_some_and(|w| Arc::strong_count(w) == 1)) else { return Claim::NoRoom };
            entries.1.remove(old);
        }
        self.used.fetch_add(key.bytes, Relaxed);
        let whole = Whole { data: Vec::with_capacity(key.bytes as usize), bytes: key.bytes, used: self.used.clone() };
        entries.0 += 1;
        let id = entries.0;
        entries.1.push(Entry { id, key: key.clone(), whole: None });
        Claim::Mine(Fill { kept: self.clone(), id, whole: Some(whole), begin: Instant::now(), patience })
    }

    /// The bytes were bad. Whatever is still coming for this pack will not be kept either.
    pub fn forget(&self, key: &Key) {
        self.entries.lock().unwrap().1.retain(|e| e.key != *key);
        self.turn.notify_all();
    }
}

/// A pack on its way. Dropped before its end, it leaves nothing behind.
pub struct Fill { kept: Arc<Kept>, id: u64, whole: Option<Whole>, begin: Instant, patience: Duration }
impl Fill {
    fn add(&mut self, data: &[u8]) -> bool {
        let Some(whole) = &mut self.whole else { return false };
        let fits = (whole.data.len() + data.len()) as u64 <= whole.bytes;
        if fits { whole.data.extend_from_slice(data); }
        fits
    }
    /// At the speed so far the rest arrives before the line is given up.
    fn soon(&self) -> bool {
        self.whole.as_ref().is_some_and(|w| self.begin.elapsed().as_secs_f64() * w.bytes as f64 <= self.patience.as_secs_f64() * w.data.len() as f64)
    }
    /// The answer has ended. Only a pack of the right size is kept, and only if nobody called it bad meanwhile.
    fn end(mut self) {
        let Some(whole) = self.whole.take().filter(|w| w.data.len() as u64 == w.bytes) else { return };
        if let Some(entry) = self.kept.entries.lock().unwrap().1.iter_mut().find(|e| e.id == self.id) { entry.whole = Some(Arc::new(whole)); }
    }
}
impl Drop for Fill {
    fn drop(&mut self) {
        self.kept.entries.lock().unwrap().1.retain(|e| e.id != self.id || e.whole.is_some());
        self.kept.turn.notify_all();
    }
}

/// Where the bytes of a part come from.
pub enum Source<R> { Line(R), Fill(R, Option<Fill>), Kept(Arc<Whole>, usize) }
impl<R: Read> Read for Source<R> {
    fn read(&mut self, into: &mut [u8]) -> io::Result<usize> {
        match self {
            Source::Line(body) => body.read(into),
            Source::Fill(body, fill) => {
                let n = body.read(into)?;
                if fill.as_mut().is_some_and(|f| !f.add(&into[..n])) { *fill = None; }
                Ok(n)
            }
            Source::Kept(whole, at) => {
                let n = (&whole.data[*at..]).read(into)?;
                *at += n;
                Ok(n)
            }
        }
    }
}
impl<R: Read> Source<R> {
    /// The part is through. The rest of the pack is read as well, so that the next part needs no line.
    pub fn finish(&mut self) {
        if !matches!(self, Source::Fill(_, Some(_))) { return; }
        let mut rest = vec![0; 65536];
        loop {
            if !matches!(self, Source::Fill(_, Some(fill)) if fill.soon()) { return; }
            match self.read(&mut rest) {
                Ok(0) => break,
                Err(e) if e.kind() != io::ErrorKind::Interrupted => return,
                _ => {}
            }
        }
        if let Source::Fill(_, fill) = self { if let Some(fill) = fill.take() { fill.end(); } }
    }
}

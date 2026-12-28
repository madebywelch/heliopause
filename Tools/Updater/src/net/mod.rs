//! The only way to the internet. https only, no cookies, no accounts, the certificates of the system.
//! Windows asks through WinHTTP, which knows the proxy of the computer. The Mac asks through ureq.
use crate::{feed::*, trouble::{Kind, Trouble}};
use std::{io::{self, Read}, sync::{Arc, Mutex}, time::Duration};

#[cfg_attr(windows, path = "windows.rs")]
#[cfg_attr(not(windows), path = "mac.rs")]
mod line;

#[derive(Clone)]
pub struct Net {
    line: line::Line,
    /// Where feeds lie. The second one is asked when the first does not answer.
    homes: Vec<String>,
    /// Where everything else lies.
    base: Arc<Mutex<String>>,
}

/// What the other side said before the first byte.
#[derive(Debug, Default)]
pub struct Head { pub status: u16, pub length: Option<u64>, pub range: Option<String>, pub kind: String, pub wait: u64 }

pub fn now() -> u64 { std::time::SystemTime::now().duration_since(std::time::UNIX_EPOCH).map_or(0, |d| d.as_secs()) }

/// The moment this launcher was built.
pub fn made() -> u64 { env!("BUILT").parse().unwrap_or(0) }
/// Certain only in one direction: no computer can be earlier than the day this launcher was made.
pub fn wrong_clock(now: u64) -> bool { now + 86400 < made() }

fn address(text: &str) -> Result<String, Trouble> {
    let here = cfg!(any(test, feature = "sample")) && text.starts_with("http://127.0.0.1:");
    if !(text.starts_with("https://") || here) || text.contains(['?', '#', '@']) {
        return Err(Trouble::new(Kind::Other, "the address of the feed has to begin with https"));
    }
    Ok(text.trim_end_matches('/').to_string())
}

impl Net {
    /// One address or two, with room between them.
    pub fn new(homes: &str) -> Result<Net, Trouble> {
        let homes = homes.split_whitespace().map(address).collect::<Result<Vec<_>, _>>()?;
        let base = homes.first().cloned().ok_or_else(|| Trouble::new(Kind::Other, "there is no address for the feed"))?;
        Ok(Net { line: line::Line::new(homes.iter().any(|h| h.starts_with("http://")))?, homes, base: Arc::new(Mutex::new(base)) })
    }
    /// The feed says that everything lies somewhere else.
    pub fn go(&self, place: &str) -> Result<(), Trouble> { *self.base.lock().unwrap() = address(place)?; Ok(()) }

    /// `again` counts tries after damaged data. It changes the address, so that no cache on the way answers with the same bytes.
    fn ask(&self, name: &str, extra: (&str, &str), again: u32, patience: Duration) -> Result<(Head, impl Read), Trouble> {
        let again = if again > 0 { format!("?again={again}") } else { String::new() };
        let base = self.base.lock().unwrap().clone();
        let (head, body) = self.line.get(&format!("{base}/{name}{again}"), &[("Accept-Encoding", "identity"), extra], patience)?;
        let said = format!("{name}: status {} {}", head.status, head.kind);
        match head.status {
            // The login page of a hotel is an answer too, but not ours. Nothing in a feed is a web page.
            200 | 206 | 511 if head.status == 511 || head.kind.starts_with("text/html") => Err(Trouble::new(Kind::Login, said)),
            200 | 206 => Ok((head, body)),
            404 | 410 => Err(Trouble::new(Kind::Gone, said)),
            _ => Err(Trouble { wait: head.wait, ..Trouble::new(Kind::NoAnswer, said) }),
        }
    }

    /// Part of a pack. A host that does not know ranges sends the whole pack, then the front is read past.
    pub fn part(&self, pack: &Pack, from: u64, to: u64, again: u32, patience: Duration) -> Result<impl Read, Trouble> {
        let (head, mut body) = self.ask(&pack.name, ("Range", &format!("bytes={from}-{}", to - 1)), again, patience)?;
        let fits = match head.status {
            206 => head.range.is_none_or(|r| r == format!("bytes {from}-{}/{}", to - 1, pack.bytes)),
            _ => head.length.is_none_or(|n| n == pack.bytes),
        };
        if !fits { return Err(Trouble::spoiled(format!("{}: another part or size than asked for", pack.name))); }
        if head.status == 200 { io::copy(&mut (&mut body).take(from), &mut io::sink()).map_err(broke)?; }
        Ok(Part { body, left: to - from })
    }

    pub fn whole(&self, name: &str, limit: u64, again: u32, patience: Duration) -> Result<Vec<u8>, Trouble> {
        let mut out = Vec::new();
        self.ask(name, ("Cache-Control", "no-cache"), again, patience)?.1.take(limit + 1).read_to_end(&mut out).map_err(broke)?;
        if out.len() as u64 > limit { return Err(Trouble::new(Kind::NoAnswer, format!("{name} is larger than allowed"))); }
        Ok(out)
    }

    pub fn feed(&self) -> Result<Envelope, Trouble> {
        let mut first = None;
        for home in &self.homes {
            self.go(home)?;
            match self.feed_here() {
                Ok(envelope) => return Ok(envelope),
                // A lost domain looks like a computer without internet: its name is not found. So the second is asked in any case.
                Err(trouble) => { first.get_or_insert(trouble); }
            }
        }
        self.go(&self.homes[0])?;
        Err(first.unwrap())
    }
    fn feed_here(&self) -> Result<Envelope, Trouble> {
        let data = self.whole(FEED, FEED_LIMIT, 0, Duration::from_secs(30)).map_err(|t| if t.kind == Kind::Gone { Trouble::new(Kind::NoAnswer, t.detail) } else { t })?;
        let kind = if data.trim_ascii_start().starts_with(b"<") { Kind::Login } else { Kind::NoAnswer };
        serde_json::from_slice(&data).map_err(|e| Trouble::new(kind, format!("{FEED}: {e}")))
    }
}

/// Exactly the bytes that were asked for. The end of the answer is read as well, only then the line can be used again.
struct Part<R> { body: R, left: u64 }
impl<R: Read> Read for Part<R> {
    fn read(&mut self, into: &mut [u8]) -> io::Result<usize> {
        if self.left == 0 || into.is_empty() { return Ok(0); }
        let most = (into.len() as u64).min(self.left) as usize;
        let n = self.body.read(&mut into[..most])?;
        self.left -= n as u64;
        if n > 0 && self.left == 0 { let _ = self.body.read(&mut [0]); }
        Ok(n)
    }
}

/// A line that broke while something came through.
pub fn broke(error: io::Error) -> Trouble { Trouble::new(Kind::NoAnswer, error) }

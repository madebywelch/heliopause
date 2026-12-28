//! Where a feed lies for the one who publishes: a folder, or a bucket that speaks S3, like Cloudflare R2.
//! Only plain files, only five verbs. Nothing here is part of the launcher.
use sha2::{Digest, Sha256};
use std::{fs, path::PathBuf, sync::{atomic::{AtomicUsize, Ordering::Relaxed}, Mutex}, time::{Duration, SystemTime}};

type Fault = Box<dyn std::error::Error + Send + Sync>;
type Done<T> = Result<T, Fault>;
fn stop<T>(text: impl Into<String>) -> Done<T> { Err(text.into().into()) }

#[derive(Clone, Debug, PartialEq)]
pub struct Thing { pub name: String, pub bytes: u64, /** Here for more than a day. */ pub old: bool, /** What the store says about the content. A folder says nothing. */ pub mark: String }

/// How long others may keep a file. A `Swap` replaces one, and only if it is still the one that was read before.
#[derive(Clone, Copy, Debug, PartialEq)]
pub enum Rule<'a> { Forever, Fresh, Swap(Option<&'a str>) }

pub enum Shelf { Folder(PathBuf), Bucket(Bucket) }

impl Shelf {
    pub fn list(&self) -> Done<Vec<Thing>> {
        match self {
            Shelf::Folder(path) => {
                fs::create_dir_all(path)?;
                let mut out = Vec::new();
                for entry in fs::read_dir(path)? {
                    let (entry, day) = (entry?, Duration::from_secs(86400));
                    let meta = entry.metadata()?;
                    if meta.is_file() { out.push(Thing { name: entry.file_name().to_string_lossy().into(), bytes: meta.len(), old: meta.modified()?.elapsed().is_ok_and(|a| a > day), mark: String::new() }); }
                }
                Ok(out)
            }
            Shelf::Bucket(bucket) => bucket.list(),
        }
    }
    /// The file and the mark of this version of it.
    pub fn get(&self, name: &str) -> Done<Option<(Vec<u8>, String)>> {
        match self {
            Shelf::Folder(path) => match fs::read(path.join(name)) {
                Ok(data) => { let mark = hex(&Sha256::digest(&data)); Ok(Some((data, mark))) }
                Err(e) if e.kind() == std::io::ErrorKind::NotFound => Ok(None),
                Err(e) => Err(e.into()),
            },
            Shelf::Bucket(bucket) => match bucket.ask("GET", name, "", &[], &[])? {
                (200, data, mark) => Ok(Some((data, mark))),
                (404, ..) => Ok(None),
                (status, data, _) => refused("GET", name, status, &data),
            },
        }
    }
    pub fn put(&self, name: &str, data: &[u8], rule: Rule) -> Done<()> {
        match self {
            Shelf::Folder(path) => {
                if let Rule::Swap(before) = rule { if self.get(name)?.map(|f| f.1).as_deref() != before { return other(); } }
                fs::write(path.join(format!(".{name}")), data)?;
                Ok(fs::rename(path.join(format!(".{name}")), path.join(name))?)
            }
            Shelf::Bucket(bucket) => {
                let keep = if rule == Rule::Forever { "public, max-age=31536000, immutable" } else { "no-cache" };
                let kind = if name.ends_with(".json") { "application/json" } else { "application/octet-stream" };
                let mut heads = vec![("cache-control", keep), ("content-type", kind)];
                match rule { Rule::Swap(Some(before)) => heads.push(("if-match", before)), Rule::Swap(None) => heads.push(("if-none-match", "*")), _ => {} }
                match bucket.ask("PUT", name, "", &heads, data)? {
                    (200..=204, ..) => Ok(()),
                    // The answer to the first try may have been lost on the way, then the second one finds its own work.
                    (412, ..) if self.get(name)?.is_some_and(|f| f.0 == data) => Ok(()),
                    (412, ..) => other(),
                    (status, text, _) => refused("PUT", name, status, &text),
                }
            }
        }
    }
    pub fn delete(&self, name: &str) -> Done<()> {
        match self {
            Shelf::Folder(path) => Ok(fs::remove_file(path.join(name))?),
            Shelf::Bucket(bucket) => match bucket.ask("DELETE", name, "", &[], &[])? { (200..=204 | 404, ..) => Ok(()), (status, text, _) => refused("DELETE", name, status, &text) },
        }
    }
}
fn other<T>() -> Done<T> { stop("Somebody else published in the meantime. Nothing was replaced. Publish again.") }
fn refused<T>(verb: &str, name: &str, status: u16, text: &[u8]) -> Done<T> {
    let text = String::from_utf8_lossy(text);
    let said = between(&text, "Message").or(between(&text, "Code")).unwrap_or_default();
    stop(format!("The store refused {verb} {name}: {status} {said}"))
}

/// Does the same work on all items, a few at a time, and stops at the first fault.
pub fn all<T: Sync, R: Send>(hands: usize, items: &[T], work: impl Fn(&T) -> Done<R> + Sync) -> Done<Vec<R>> {
    let (next, out, fault) = (AtomicUsize::new(0), Mutex::new(Vec::new()), Mutex::new(None));
    std::thread::scope(|scope| for _ in 0..hands.min(items.len()) {
        scope.spawn(|| loop {
            let i = next.fetch_add(1, Relaxed);
            if i >= items.len() || fault.lock().unwrap().is_some() { return; }
            match work(&items[i]) { Ok(r) => out.lock().unwrap().push((i, r)), Err(f) => { fault.lock().unwrap().get_or_insert(f); } }
        });
    });
    if let Some(fault) = fault.into_inner().unwrap() { return Err(fault); }
    let mut out = out.into_inner().unwrap();
    out.sort_by_key(|o| o.0);
    Ok(out.into_iter().map(|o| o.1).collect())
}

pub struct Bucket { agent: ureq::Agent, scheme: String, host: String, path: String, id: String, secret: String }

impl Bucket {
    /// `address` is https://ACCOUNT.r2.cloudflarestorage.com/BUCKET
    pub fn new(address: &str, id: &str, secret: &str) -> Done<Bucket> {
        let Some((scheme, rest)) = address.trim_end_matches('/').split_once("://") else { return stop("The address of the store has to begin with https://") };
        if scheme != "https" && !rest.starts_with("127.0.0.1:") { return stop("The address of the store has to begin with https://"); }
        let Some((host, bucket)) = rest.split_once('/') else { return stop("The address of the store ends with the name of the bucket.") };
        if id.is_empty() || secret.is_empty() { return stop("There is no key for the store."); }
        let tls = ureq::tls::TlsConfig::builder().provider(ureq::tls::TlsProvider::NativeTls).root_certs(ureq::tls::RootCerts::PlatformVerifier).build();
        let agent = ureq::Agent::config_builder().http_status_as_error(false).max_redirects(0).tls_config(tls).timeout_connect(Some(Duration::from_secs(15)))
            .timeout_recv_response(Some(Duration::from_secs(60))).timeout_global(Some(Duration::from_secs(600))).build().new_agent();
        Ok(Bucket { agent, scheme: scheme.into(), host: host.into(), path: format!("/{bucket}"), id: id.into(), secret: secret.into() })
    }

    fn list(&self) -> Done<Vec<Thing>> {
        let day = stamp(SystemTime::now() - Duration::from_secs(86400));
        let day = format!("{}-{}-{}T{}:{}:{}", &day[..4], &day[4..6], &day[6..8], &day[9..11], &day[11..13], &day[13..15]);
        let (mut out, mut from) = (Vec::new(), String::new());
        loop {
            let query = if from.is_empty() { "list-type=2".into() } else { format!("continuation-token={}&list-type=2", quote(&from)) };
            let (status, data, _) = self.ask("GET", "", &query, &[], &[])?;
            if status != 200 { return refused("LIST", "", status, &data); }
            let text = String::from_utf8(data)?;
            for part in text.split("<Contents>").skip(1) {
                let (Some(name), Some(bytes), Some(when)) = (between(part, "Key"), between(part, "Size"), between(part, "LastModified")) else { return stop("The store lists its files in a way that cannot be read.") };
                out.push(Thing { name: name.into(), bytes: bytes.parse()?, old: when < day.as_str(), mark: between(part, "ETag").unwrap_or_default().replace("&quot;", "").replace('"', "") });
            }
            match between(&text, "NextContinuationToken") { Some(next) if between(&text, "IsTruncated") == Some("true") => from = next.into(), _ => return Ok(out) }
        }
    }

    /// Asks again when the line or the store has a bad moment.
    fn ask(&self, verb: &str, name: &str, query: &str, heads: &[(&str, &str)], data: &[u8]) -> Done<(u16, Vec<u8>, String)> {
        let mut turn = 0;
        loop {
            let result = self.once(verb, name, query, heads, data);
            if turn == 7 || matches!(&result, Ok((status, ..)) if ![408, 429].contains(status) && *status < 500) { return result; }
            std::thread::sleep(Duration::from_millis(400 << turn));
            turn += 1;
        }
    }
    fn once(&self, verb: &str, name: &str, query: &str, heads: &[(&str, &str)], data: &[u8]) -> Done<(u16, Vec<u8>, String)> {
        let path = if name.is_empty() { self.path.clone() } else { format!("{}/{name}", self.path) };
        let (stamp, body) = (stamp(SystemTime::now()), hex(&Sha256::digest(data)));
        let mut heads = heads.to_vec();
        heads.extend([("host", self.host.as_str()), ("x-amz-content-sha256", &body), ("x-amz-date", &stamp)]);
        let proof = self.sign(verb, &path, query, &mut heads, &body, &stamp, "auto");
        let address = format!("{}://{}{path}{}{query}", self.scheme, self.host, if query.is_empty() { "" } else { "?" });
        let mut request = ureq::http::Request::builder().method(verb).uri(address).header("authorization", proof);
        for (name, value) in heads.iter().filter(|h| h.0 != "host") { request = request.header(*name, *value); }
        let mut answer = if verb == "PUT" { self.agent.run(request.body(data)?)? } else { self.agent.run(request.body(())?)? };
        let mark = answer.headers().get("etag").and_then(|v| v.to_str().ok()).unwrap_or_default().to_string();
        Ok((answer.status().as_u16(), answer.body_mut().with_config().limit(1 << 30).read_to_vec()?, mark))
    }

    /// AWS Signature Version 4, the way R2 wants it.
    #[allow(clippy::too_many_arguments)]
    fn sign(&self, verb: &str, path: &str, query: &str, heads: &mut [(&str, &str)], body: &str, stamp: &str, region: &str) -> String {
        heads.sort();
        let lines: String = heads.iter().map(|(name, value)| format!("{name}:{}\n", value.trim())).collect();
        let names = heads.iter().map(|h| h.0).collect::<Vec<_>>().join(";");
        let asked = format!("{verb}\n{path}\n{query}\n{lines}\n{names}\n{body}");
        let scope = format!("{}/{region}/s3/aws4_request", &stamp[..8]);
        let text = format!("AWS4-HMAC-SHA256\n{stamp}\n{scope}\n{}", hex(&Sha256::digest(asked.as_bytes())));
        let key = [&stamp[..8], region, "s3", "aws4_request"].iter().fold(format!("AWS4{}", self.secret).into_bytes(), |key, part| hmac(&key, part.as_bytes()));
        format!("AWS4-HMAC-SHA256 Credential={}/{scope},SignedHeaders={names},Signature={}", self.id, hex(&hmac(&key, text.as_bytes())))
    }
}

fn hmac(key: &[u8], text: &[u8]) -> Vec<u8> {
    let mut pad = [0u8; 64];
    if key.len() > 64 { pad[..32].copy_from_slice(&Sha256::digest(key)); } else { pad[..key.len()].copy_from_slice(key); }
    let inner = Sha256::new().chain_update(pad.map(|b| b ^ 0x36)).chain_update(text).finalize();
    Sha256::new().chain_update(pad.map(|b| b ^ 0x5c)).chain_update(inner).finalize().to_vec()
}
fn hex(data: &[u8]) -> String { data.iter().map(|b| format!("{b:02x}")).collect() }
fn quote(text: &str) -> String { text.bytes().map(|b| if b.is_ascii_alphanumeric() || b"-_.~".contains(&b) { (b as char).to_string() } else { format!("%{b:02X}") }).collect() }
fn between<'a>(text: &'a str, tag: &str) -> Option<&'a str> {
    let from = text.find(&format!("<{tag}>"))? + tag.len() + 2;
    Some(&text[from..from + text[from..].find(&format!("</{tag}>"))?])
}
/// 20261227T220000Z
fn stamp(time: SystemTime) -> String {
    let text = crate::report::date(time.duration_since(SystemTime::UNIX_EPOCH).map_or(0, |d| d.as_secs()));
    let digits: String = text.chars().filter(char::is_ascii_digit).collect();
    format!("{}T{}Z", &digits[..8], &digits[8..])
}

#[cfg(test)]
mod tests {
    use super::*;
    /// The examples Amazon gives for this signature: the first ten bytes of test.txt, and a list of files.
    #[test]
    fn the_signature_is_the_one_amazon_shows() {
        let bucket = Bucket::new("https://examplebucket.s3.amazonaws.com/x", "AKIAIOSFODNN7EXAMPLE", "wJalrXUtnFEMI/K7MDENG/bPxRfiCYEXAMPLEKEY").unwrap();
        let none = hex(&Sha256::digest(b""));
        let mut heads = [("host", "examplebucket.s3.amazonaws.com"), ("range", "bytes=0-9"), ("x-amz-content-sha256", none.as_str()), ("x-amz-date", "20130524T000000Z")];
        let proof = bucket.sign("GET", "/test.txt", "", &mut heads, &none, "20130524T000000Z", "us-east-1");
        assert!(proof.ends_with("Signature=f0e8bdb87c964420e857bd35b5d6ed310bd44f0170aba48dd91039c6036bdb41"), "{proof}");
        let mut heads = [("host", "examplebucket.s3.amazonaws.com"), ("x-amz-content-sha256", none.as_str()), ("x-amz-date", "20130524T000000Z")];
        let proof = bucket.sign("GET", "/", "max-keys=2&prefix=J", &mut heads, &none, "20130524T000000Z", "us-east-1");
        assert!(proof.ends_with("Signature=34b48302e7b5fa45bde8084f4b7868a86f0a534bc59db6670ed5711ef69dc6f7"), "{proof}");
        assert_eq!(stamp(SystemTime::UNIX_EPOCH + Duration::from_secs(1_798_416_000)), "20261228T000000Z");
    }
}

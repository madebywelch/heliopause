use super::{now, wrong_clock, Head};
use crate::trouble::{Kind, Trouble};
use std::{io::{ErrorKind, Read}, time::Duration};
use ureq::{tls::{RootCerts, TlsConfig, TlsProvider}, Agent, Error};

#[derive(Clone)]
pub struct Line(Agent);

impl Line {
    pub fn new(here: bool) -> Result<Line, Trouble> {
        Ok(Line(Agent::config_builder()
            .https_only(!here).max_redirects(5).http_status_as_error(false)
            .timeout_resolve(Some(Duration::from_secs(10)))
            .timeout_connect(Some(Duration::from_secs(15)))
            .timeout_recv_response(Some(Duration::from_secs(20)))
            .user_agent("HeliopauseLauncher")
            .tls_config(TlsConfig::builder().provider(TlsProvider::NativeTls).root_certs(RootCerts::PlatformVerifier).build())
            .build().new_agent()))
    }
    /// `patience` is the time for everything after the head. A line that is alive but slower than that is asked for less next time.
    pub fn get(&self, address: &str, heads: &[(&str, &str)], patience: Duration) -> Result<(Head, impl Read), Trouble> {
        let request = heads.iter().fold(self.0.get(address), |r, (name, value)| r.header(*name, *value));
        let answer = request.config().timeout_recv_body(Some(patience)).build().call().map_err(sort)?;
        let text = |name: &str| answer.headers().get(name).and_then(|v| v.to_str().ok()).map(str::to_string);
        let head = Head { status: answer.status().as_u16(), length: text("content-length").and_then(|v| v.parse().ok()), range: text("content-range"),
            kind: text("content-type").unwrap_or_default().to_lowercase(), wait: text("retry-after").and_then(|v| v.parse().ok()).unwrap_or(0) };
        Ok((head, answer.into_body().into_with_config().limit(u64::MAX).reader()))
    }
}

fn sort(error: Error) -> Trouble {
    let text = error.to_string();
    let low = text.to_lowercase();
    let kind = match &error {
        Error::HostNotFound => Kind::Offline,
        Error::Io(e) if matches!(e.kind(), ErrorKind::NetworkUnreachable | ErrorKind::HostUnreachable | ErrorKind::NetworkDown) || low.contains("lookup address") => Kind::Offline,
        _ if wrong_clock(now()) || low.contains("expired") || low.contains("not yet valid") || low.contains("validity period") => Kind::Clock,
        // Somebody else answers in our name: a network that shows its login page, or one that reads along.
        _ if ["certificate", "trusted", "mismatch"].iter().any(|w| low.contains(w)) => Kind::Login,
        _ => Kind::NoAnswer,
    };
    Trouble::new(kind, text)
}

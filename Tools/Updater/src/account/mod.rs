//! One worker owns the rotating launcher grant. Neither the window nor Play waits for it.
use crate::{platform, view::Action};
use base64::{engine::general_purpose::URL_SAFE_NO_PAD, Engine};
use percent_encoding::{percent_decode_str, utf8_percent_encode, NON_ALPHANUMERIC};
use serde::Deserialize;
use sha2::{Digest, Sha256};
use std::{
    io::{BufRead, BufReader, Read, Write},
    net::TcpListener,
    process::ChildStdin,
    sync::{mpsc, Arc, Mutex},
    thread,
    time::{Duration, Instant},
};

use ureq::tls::{RootCerts, TlsConfig, TlsProvider};

mod vault;

#[cfg(not(feature = "sample"))]
fn issuer() -> Option<String> {
    Some("https://account.playheliopause.com".into())
}

#[cfg(feature = "sample")]
fn issuer() -> Option<String> {
    let origin = std::env::var("HELIOPAUSE_ACCOUNT_ISSUER").ok()?;
    let port = origin.strip_prefix("http://127.0.0.1:")?.parse::<u16>().ok()?;
    (port != 0 && origin == format!("http://127.0.0.1:{port}")).then_some(origin)
}

#[cfg(all(test, not(feature = "sample")))]
#[test]
fn real_issuer_ignores_environment() {
    assert_eq!(issuer().as_deref(), Some("https://account.playheliopause.com"));
}

pub type Display = (String, Option<Action>);
pub struct Account {
    display: Arc<Mutex<Display>>,
    send: mpsc::Sender<Request>,
}

enum Request {
    SignIn,
    SignOut,
    ChooseName,
    Focused,
    Play(ChildStdin, Instant),
}

impl Account {
    pub fn start() -> Option<Self> {
        let issuer = issuer()?;
        let (send, inbox) = mpsc::channel();
        let display = Arc::new(Mutex::new((String::new(), None)));
        let status = display.clone();
        thread::spawn(move || {
            let mut session = Session {
                refresh: vault::load(&issuer), issuer, access: None, status,
                http: ureq::Agent::config_builder().proxy(None).max_redirects(0)
                    .https_only(!cfg!(feature = "sample"))
                    .tls_config(TlsConfig::builder().provider(TlsProvider::NativeTls)
                        .root_certs(RootCerts::PlatformVerifier).build())
                    .timeout_global(Some(Duration::from_secs(2))).http_status_as_error(false)
                    .build().new_agent(),
            };
            if session.refresh.is_some() { session.renew(); }
            else { session.show("", Some(Action::SignIn)); }
            let mut choosing = false;
            for request in inbox {
                match request {
                    Request::SignIn if session.refresh.is_none() => {
                        session.show("Continue in your browser", None);
                        if !session.sign_in() { session.show("", Some(Action::SignIn)); }
                    }
                    Request::SignOut => { choosing = false; session.forget(); }
                    Request::ChooseName => {
                        choosing = true;
                        platform::open(&session.issuer);
                    }
                    Request::Focused if choosing => {
                        choosing = false;
                        session.renew();
                    }
                    Request::Play(mut pipe, start) if start.elapsed() < Duration::from_secs(5) => {
                        if let Some(code) = session.game_code() {
                            if start.elapsed() < Duration::from_secs(5) { let _ = pipe.write_all(code.as_bytes()); }
                        }
                    }
                    _ => {}
                }
            }
        });
        Some(Self { display, send })
    }

    pub fn display(&self) -> Display { self.display.lock().unwrap().clone() }

    pub fn act(&self, action: Action) {
        let mut display = self.display.lock().unwrap();
        if display.1 == Some(Action::ChooseName) {
            if action == Action::ChooseName {
                let _ = self.send.send(Request::ChooseName);
                return;
            }
            if action != Action::SignOut { return; }
        } else if display.1 != Some(action) { return; }
        display.1 = None;
        let _ = self.send.send(if action == Action::SignIn { Request::SignIn } else { Request::SignOut });
    }

    pub fn focused(&self) {
        if self.display().1 == Some(Action::ChooseName) { let _ = self.send.send(Request::Focused); }
    }

    pub fn handoff(&self, pipe: ChildStdin) {
        // Drop the writer immediately if the browser is still open.
        let (text, action) = self.display();
        if matches!(action, Some(Action::SignOut | Action::ChooseName)) || (action.is_none() && text.is_empty()) {
            let _ = self.send.send(Request::Play(pipe, Instant::now()));
        }
    }
}

struct Session {
    issuer: String,
    http: ureq::Agent,
    refresh: Option<String>,
    access: Option<(String, Instant)>,
    status: Arc<Mutex<Display>>,
}

#[derive(Deserialize)]
struct Tokens {
    access_token: String,
    refresh_token: String,
    pilot_name: Option<String>,
    expires_in: Option<u64>,
}

fn encode(value: &str) -> String { utf8_percent_encode(value, NON_ALPHANUMERIC).to_string() }

impl Session {
    fn show(&self, text: &str, action: Option<Action>) {
        *self.status.lock().unwrap() = (text.to_owned(), action);
    }

    fn post(&self, path: &str, form: Option<&str>) -> Option<(u16, serde_json::Value)> {
        let request = self.http.post(format!("{}/api/auth/oauth2/{path}", self.issuer));
        let response = match form {
            Some(body) => request.header("Content-Type", "application/x-www-form-urlencoded")
                .send(format!("client_id=heliopause-launcher&{body}")),
            None => request.header("Authorization", format!("Bearer {}", self.access.as_ref()?.0)).send_empty(),
        }.ok()?;
        let status = response.status().as_u16();
        let body = response.into_body().into_with_config().limit(16384).read_to_vec().ok()?;
        Some((status, serde_json::from_slice(&body).unwrap_or_default()))
    }

    fn forget(&mut self) {
        self.access = None;
        if vault::clear(&self.issuer) { self.show("", Some(Action::SignIn)); }
        else { self.show("Could not clear saved sign-in", Some(Action::SignOut)); }
        if let Some(token) = self.refresh.take() {
            let _ = self.post("revoke", Some(&format!("token_type_hint=refresh_token&token={}", encode(&token))));
        }
    }

    fn exchange(&mut self, form: &str) -> bool {
        let Some((status, value)) = self.post("token", Some(form)) else { return false };
        if self.refresh.is_some() && (matches!(status, 401 | 403) || (status == 400 && value["error"] == "invalid_grant")) {
            self.forget();
            return false;
        }
        if status != 200 { return false; }
        let Ok(tokens) = serde_json::from_value::<Tokens>(value) else { return false };
        if tokens.access_token.is_empty() || tokens.refresh_token.is_empty() { return false; }
        let saved = vault::save(&self.issuer, &tokens.refresh_token);
        self.refresh = Some(tokens.refresh_token);
        let life = tokens.expires_in.unwrap_or(60).min(3600).saturating_sub(10);
        self.access = Some((tokens.access_token, Instant::now() + Duration::from_secs(life)));
        let mut name: String = tokens.pilot_name.unwrap_or_default().chars().filter(|c| !c.is_control()).take(32).collect();
        let action = if name.trim().is_empty() { Action::ChooseName } else { Action::SignOut };
        if !saved { name.push_str(" (this session only)"); }
        self.show(&name, Some(action));
        true
    }

    fn renew(&mut self) -> bool {
        let Some(token) = &self.refresh else { return false };
        self.show("Checking sign-in", Some(Action::SignOut));
        let ok = self.exchange(&format!("grant_type=refresh_token&refresh_token={}", encode(token)));
        if !ok && self.refresh.is_some() { self.show("Offline", Some(Action::SignOut)); }
        ok
    }

    fn game_code(&mut self) -> Option<String> {
        if self.access.as_ref().is_none_or(|(_, until)| Instant::now() >= *until) && !self.renew() { return None; }
        let (status, value) = self.post("game-code", None)?;
        if status != 200 {
            self.access = None;
            if matches!(status, 400 | 401 | 403) { self.forget(); }
            return None;
        }
        let code = value["code"].as_str()?;
        (code.len() == 43 && code.bytes().all(|b| b.is_ascii_alphanumeric() || matches!(b, b'_' | b'-'))).then(|| code.into())
    }

    fn sign_in(&mut self) -> bool {
        let Some((code, verifier, redirect)) = authorize(&self.issuer) else { return false };
        self.exchange(&format!("grant_type=authorization_code&code={}&code_verifier={verifier}&redirect_uri={}", encode(&code), encode(&redirect)))
    }
}

fn random() -> Option<String> {
    let mut bytes = [0; 32];
    getrandom::fill(&mut bytes).ok()?;
    Some(URL_SAFE_NO_PAD.encode(bytes))
}

fn authorize(issuer: &str) -> Option<(String, String, String)> {
    let listener = TcpListener::bind(("127.0.0.1", 0)).ok()?;
    listener.set_nonblocking(true).ok()?;
    let redirect = format!("http://{}/callback", listener.local_addr().ok()?);
    let (state, verifier) = (random()?, random()?);
    let challenge = URL_SAFE_NO_PAD.encode(Sha256::digest(verifier.as_bytes()));
    platform::open(&format!("{issuer}/api/auth/oauth2/authorize?client_id=heliopause-launcher&response_type=code&scope=offline_access&redirect_uri={}&state={state}&code_challenge_method=S256&code_challenge={challenge}", encode(&redirect)));
    let start = Instant::now();
    while start.elapsed() < Duration::from_secs(300) {
        let (mut stream, _) = match listener.accept() {
            Ok(pair) => pair,
            Err(e) if e.kind() == std::io::ErrorKind::WouldBlock => { thread::sleep(Duration::from_millis(50)); continue; }
            Err(_) => return None,
        };
        stream.set_nonblocking(false).ok()?;
        stream.set_read_timeout(Some(Duration::from_secs(1))).ok()?;
        stream.set_write_timeout(Some(Duration::from_secs(1))).ok()?;
        let mut line = String::new();
        let mut reader = BufReader::new((&stream).take(8192));
        if reader.read_line(&mut line).is_err() { continue; }
        let result = callback(&line, &state);
        let (status, text) = if result.is_some() { ("200 OK", "Return to the Heliopause launcher.") } else { ("400 Bad Request", "Invalid sign-in.") };
        let _ = write!(stream, "HTTP/1.1 {status}\r\nContent-Type: text/plain\r\nCache-Control: no-store\r\nConnection: close\r\n\r\n{text}");
        match result {
            Some(Callback::Code(code)) => return Some((code, verifier, redirect)),
            Some(Callback::Refused) => return None,
            None => continue,
        }
    }
    None
}

enum Callback { Code(String), Refused }

// A refusal ends this attempt only if it belongs to the pending request.
fn callback(line: &str, state: &str) -> Option<Callback> {
    let (query, _) = line.strip_prefix("GET /callback?")?.split_once(" HTTP/")?;
    let mut result = None;
    let mut matched = false;
    for pair in query.split('&') {
        let (key, value) = pair.split_once('=')?;
        let value = percent_decode_str(value).decode_utf8().ok()?;
        match key {
            "code" if result.is_none() && !value.is_empty() => result = Some(Callback::Code(value.into_owned())),
            "error" if result.is_none() && !value.is_empty() => result = Some(Callback::Refused),
            "state" if !matched && value == state => matched = true,
            "state" | "code" | "error" => return None,
            _ => {}
        }
    }
    result.filter(|_| matched)
}

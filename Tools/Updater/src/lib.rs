//! The launcher of Heliopause: one source for Windows and Mac.
#[cfg(all(feature = "launcher", feature = "local-accounts"))] mod account;
#[cfg(feature = "launcher")] pub mod download;
#[cfg(feature = "launcher")] pub mod draw;
#[cfg(feature = "launcher")] pub mod engine;
pub mod feed;
#[cfg(feature = "launcher")] mod install;
pub mod net;
pub mod platform;
pub mod report;
#[cfg(all(unix, feature = "publish"))]
pub mod shelf;
#[cfg(feature = "launcher")] pub mod starter;
pub mod store;
pub mod trouble;
#[cfg(feature = "launcher")] pub mod view;

/// The number of this launcher, the first number in Cargo.toml.
pub const LAUNCHER: u32 = {
    let text = env!("CARGO_PKG_VERSION_MAJOR").as_bytes();
    let (mut value, mut i) = (0u32, 0);
    while i < text.len() { value = value * 10 + (text[i] - b'0') as u32; i += 1; }
    value
};

/// The number this launcher goes by. In tests a file beside the program says it, so that one program can play them all.
pub fn number() -> u32 { platform::beside("number").and_then(|t| t.trim().parse().ok()).unwrap_or(LAUNCHER) }

/// Lies in every launcher, so that the tool that publishes can see what it is about to give away.
pub const MARK: &str = concat!("HELIOPAUSE LAUNCHER ", env!("CARGO_PKG_VERSION_MAJOR"), " ", env!("KIND"), ";");

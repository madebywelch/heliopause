//! Real hosts, only by hand: cargo test --features sample --test hosts -- --ignored
use launcher::{feed::Pack, net::Net, trouble::Kind};
use std::{io::Read, time::Duration};

#[test]
#[ignore = "needs the internet"]
fn real_hosts_answer_as_expected() {
    // GitHub Releases: a redirect to another host, and a part of a large file.
    let github = Net::new("https://github.com/mstorsjo/llvm-mingw/releases/download/20261215").unwrap();
    let pack = Pack { name: "llvm-mingw-20261215-ucrt-macos-universal.tar.xz".into(), bytes: 125_039_136 };
    let mut part = Vec::new();
    github.part(&pack, 0, 6, 0, Duration::from_secs(30)).unwrap().read_to_end(&mut part).unwrap();
    assert_eq!(part, [0xfd, b'7', b'z', b'X', b'Z', 0]);
    let mut part = Vec::new();
    github.part(&pack, 50_000_000, 51_000_000, 0, Duration::from_secs(30)).unwrap().read_to_end(&mut part).unwrap();
    assert_eq!(part.len(), 1_000_000);
    // A bucket of somebody else behind the cache of Cloudflare: a part, the same part past the cache, and a file that is not there.
    let bucket = Net::new("https://releases.astral.sh/github/uv/releases/download/0.9.0").unwrap();
    let pack = Pack { name: "uv-aarch64-apple-darwin.tar.gz".into(), bytes: 18_240_354 };
    let parts = [0, 1].map(|again| { let mut part = Vec::new(); bucket.part(&pack, 1_000_000, 1_065_536, again, Duration::from_secs(30)).unwrap().read_to_end(&mut part).unwrap(); part });
    assert!(parts[0].len() == 65_536 && parts[0] == parts[1]);
    assert_eq!(bucket.part(&Pack { name: "none.bin".into(), ..pack.clone() }, 0, 9, 0, Duration::from_secs(30)).err().unwrap().kind, Kind::Gone);
    assert_eq!(bucket.part(&Pack { bytes: 5_000_000, ..pack }, 0, 9, 0, Duration::from_secs(30)).err().unwrap().kind, Kind::Spoiled, "another size than the list says");
    let kind = |address: &str| { let e = Net::new(address).unwrap().feed().unwrap_err(); println!("{address}: {e:?}"); e.kind };
    assert_eq!(kind("https://github.com/mstorsjo/llvm-mingw/releases/download/none"), Kind::NoAnswer);
    // A web page where there should be a feed: 404 there, or a page.
    assert!([Kind::NoAnswer, Kind::Login].contains(&kind("https://www.cloudflare.com")));
    assert_eq!(kind("https://nobody.invalid"), Kind::Offline);
    assert_eq!(kind("https://127.0.0.1:9"), Kind::NoAnswer);
    // Wine only says that the line broke here. Windows says why.
    let wine = std::env::var_os("WINEPREFIX").is_some();
    assert_eq!(kind("https://expired.badssl.com"), if wine { Kind::NoAnswer } else { Kind::Clock });
    for wrong in ["https://wrong.host.badssl.com", "https://self-signed.badssl.com", "https://untrusted-root.badssl.com"] { assert_eq!(kind(wrong), if wine { Kind::NoAnswer } else { Kind::Login }); }
}

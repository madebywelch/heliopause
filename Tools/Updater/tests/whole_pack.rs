//! A host that knows no ranges sends the whole pack for every part. It is loaded once and then kept for a while.
mod bench;
use bench::*;
use launcher::{feed::Pack, net::Net};
use std::{io::{self, Read}, sync::{atomic::Ordering::Relaxed, Arc, LazyLock}, time::{Duration, Instant}};

const PACK: usize = 8 * 1024 * 1024;
const PATIENCE: Duration = Duration::from_secs(15);

/// Another pack for every seed. The noise is made once, that is the slow part.
fn bytes(seed: usize) -> Vec<u8> {
    static NOISE: LazyLock<Vec<u8>> = LazyLock::new(|| noise(1, PACK));
    let mut data = NOISE.clone();
    data.rotate_left(seed * 1001);
    data
}
fn host(plain: bool, packs: &[(&str, &[u8])]) -> (Arc<Host>, Net) {
    let host = Host::default();
    host.plain.store(plain, Relaxed);
    for (name, data) in packs { host.files.lock().unwrap().insert(name.to_string(), data.to_vec()); }
    let (host, port) = host.open();
    (host, Net::new(&format!("http://127.0.0.1:{port}")).unwrap())
}
fn pack(name: &str) -> Pack { Pack { name: name.into(), bytes: PACK as u64 } }
fn part(net: &Net, name: &str, from: usize, to: usize, again: u32) -> io::Result<Vec<u8>> {
    let mut data = Vec::new();
    net.part(&pack(name), from as u64, to as u64, again, PATIENCE).unwrap().read_to_end(&mut data)?;
    assert_eq!(data.len(), to - from);
    Ok(data)
}
/// Exactly so many bytes since the last question. The host counts just after it sends, so the last ones may need a moment.
fn sent(host: &Host, bytes: usize) {
    let begin = Instant::now();
    while (host.sent.load(Relaxed) as usize) < bytes && begin.elapsed() < PATIENCE { std::thread::sleep(Duration::from_millis(5)); }
    assert_eq!(host.sent.swap(0, Relaxed) as usize, bytes);
}

#[test]
fn separate_parts_load_the_pack_once() {
    let data = bytes(1);
    let (host, net) = host(true, &[("a", &data)]);
    for (from, to) in [(PACK - 900_000, PACK - 800_000), (PACK - 500_000, PACK - 400_000), (PACK - 1000, PACK), (0, 1000)] {
        assert!(part(&net.clone(), "a", from, to, 0).unwrap() == data[from..to]);
    }
    sent(&host, PACK);
    assert_eq!(host.asked.load(Relaxed), 1);
}

#[test]
fn a_part_at_the_front_keeps_the_pack_too() {
    let data = bytes(2);
    let (host, net) = host(true, &[("a", &data)]);
    assert!(part(&net, "a", 0, 1000, 0).unwrap() == data[..1000]);
    assert!(part(&net, "a", PACK - 1000, PACK, 0).unwrap() == data[PACK - 1000..]);
    sent(&host, PACK);
}

#[test]
fn six_lines_at_once_get_the_right_bytes() {
    let data = bytes(3);
    let (host, net) = host(true, &[("a", &data)]);
    std::thread::scope(|scope| for i in 0..6 {
        let (net, data) = (net.clone(), &data);
        scope.spawn(move || { let from = PACK - 1_000_000 + i * 150_000; assert!(part(&net, "a", from, from + 50_000, 0).unwrap() == data[from..from + 50_000]); });
    });
    let asked = host.asked.load(Relaxed);
    part(&net, "a", 5, 10, 0).unwrap();
    assert_eq!(host.asked.load(Relaxed), asked);
}

#[test]
fn a_broken_answer_is_not_kept() {
    let data = bytes(4);
    let (host, net) = host(true, &[("a", &data)]);
    host.cut.store(3_000_000, Relaxed);
    assert!(part(&net, "a", 0, 1000, 0).unwrap() == data[..1000], "what came through still counts");
    host.sent.store(0, Relaxed);
    assert!(net.part(&pack("a"), PACK as u64 - 1000, PACK as u64, 0, PATIENCE).is_err());
    host.cut.store(0, Relaxed);
    host.sent.store(0, Relaxed);
    assert!(part(&net, "a", PACK - 1000, PACK, 0).unwrap() == data[PACK - 1000..]);
    sent(&host, PACK);
}

#[test]
fn a_retry_loads_fresh_bytes() {
    let good = bytes(5);
    let mut bad = good.clone();
    bad[PACK - 500] ^= 1;
    let (host, net) = host(true, &[("a", &bad)]);
    let tail = |again| part(&net, "a", PACK - 1000, PACK, again).unwrap();
    assert!(tail(0) == bad[PACK - 1000..]);
    sent(&host, PACK);
    host.files.lock().unwrap().insert("a".into(), good.clone());
    assert!(tail(1) == good[PACK - 1000..]);
    sent(&host, PACK);
    assert!(tail(0) == good[PACK - 1000..], "the bad pack is gone for everybody");
    sent(&host, 0);
    tail(2);
    sent(&host, PACK); // every retry asks the host
}

#[test]
fn a_retry_also_discards_what_is_still_coming() {
    let good = bytes(6);
    let mut bad = good.clone();
    bad[PACK - 500] ^= 1;
    let (host, net) = host(true, &[("a", &bad)]);
    let mut slow = net.part(&pack("a"), 0, 1000, 0, PATIENCE).unwrap();
    host.files.lock().unwrap().insert("a".into(), good.clone());
    assert!(part(&net, "a", PACK - 1000, PACK, 1).unwrap() == good[PACK - 1000..]);
    slow.read_to_end(&mut Vec::new()).unwrap();
    drop(slow);
    assert!(part(&net, "a", PACK - 1000, PACK, 0).unwrap() == good[PACK - 1000..]);
}

#[test]
fn the_oldest_pack_makes_room() {
    let data = [7, 8, 9].map(|seed| bytes(seed));
    let (host, net) = host(true, &[("a", &data[0]), ("b", &data[1]), ("c", &data[2])]);
    for name in ["a", "b", "a", "c"] { part(&net, name, 0, 1000, 0).unwrap(); }
    sent(&host, 3 * PACK);
    part(&net, "a", 0, 1000, 0).unwrap();
    part(&net, "c", 0, 1000, 0).unwrap();
    sent(&host, 0); // a was used after b
    part(&net, "b", 0, 1000, 0).unwrap();
    sent(&host, PACK);
}

#[test]
fn packs_in_use_hold_their_room() {
    let data = [10, 11, 12].map(|seed| bytes(seed));
    let (host, net) = host(true, &[("a", &data[0]), ("b", &data[1]), ("c", &data[2])]);
    for name in ["a", "b"] { part(&net, name, 0, 1000, 0).unwrap(); }
    let mut open = ["a", "b"].map(|name| net.part(&pack(name), 0, PACK as u64, 0, PATIENCE).unwrap());
    sent(&host, 2 * PACK);
    for _ in 0..2 { assert!(part(&net, "c", PACK - 1000, PACK, 0).unwrap() == data[2][PACK - 1000..]); }
    sent(&host, 2 * PACK); // no room, so it is not kept
    for (body, data) in open.iter_mut().zip(&data) { let mut got = Vec::new(); body.read_to_end(&mut got).unwrap(); assert!(got == *data); }
}

#[test]
fn a_silent_pack_holds_up_no_other() {
    let data = bytes(13);
    let (host, net) = host(true, &[("a", &data), ("b", &data)]);
    host.silent.store(1, Relaxed);
    let stuck = net.clone();
    let stuck = std::thread::spawn(move || stuck.part(&pack("a"), PACK as u64 - 1000, PACK as u64, 0, Duration::from_secs(8)).is_err());
    let begin = Instant::now();
    while host.silent.load(Relaxed) > 0 { assert!(begin.elapsed() < PATIENCE); std::thread::sleep(Duration::from_millis(5)); }
    assert!(part(&net, "b", PACK - 1000, PACK, 0).unwrap() == data[PACK - 1000..]);
    assert!(!stuck.is_finished(), "b came while a was still silent");
    assert!(stuck.join().unwrap());
    assert!(part(&net, "a", PACK - 1000, PACK, 0).unwrap() == data[PACK - 1000..]);
}

#[test]
fn another_origin_is_another_pack() {
    let data = [14, 15].map(|seed| bytes(seed));
    let (_one, net) = host(true, &[("a", &data[0])]);
    let (_two, port) = { let two = Host::default(); two.plain.store(true, Relaxed); two.files.lock().unwrap().insert("a".into(), data[1].clone()); two.open() };
    assert!(part(&net, "a", 0, 1000, 0).unwrap() == data[0][..1000]);
    net.go(&format!("http://127.0.0.1:{port}")).unwrap();
    assert!(part(&net, "a", 0, 1000, 0).unwrap() == data[1][..1000]);
}

#[test]
fn a_host_with_ranges_sends_only_the_part() {
    let data = bytes(16);
    let (host, net) = host(false, &[("a", &data)]);
    for _ in 0..2 { assert!(part(&net, "a", 2_000_000, 2_100_000, 0).unwrap() == data[2_000_000..2_100_000]); }
    sent(&host, 200_000);
    assert_eq!(host.asked.load(Relaxed), 2, "nothing of it is kept");
}

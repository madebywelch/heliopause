//! Two signed local builds. No download, even for Restore.
use base64::{engine::general_purpose::STANDARD as BASE64, Engine};
use ed25519_dalek::{Signer, SigningKey};
use launcher::{feed::*, store::{id, Store}, trouble::{Help, Kind}};
use std::{collections::BTreeMap, fs};

fn install(store: &Store, key: &SigningKey, build: u32) {
    let run = "Game.exe";
    let data = "game.assets";
    let program = build.to_le_bytes();
    let list = List {
        packs: vec![Pack { name: "game.bin".into(), bytes: 4 }],
        pieces: vec![Piece { hash: mark(&program), bytes: 4, pack: 0, offset: 0, packed: 4 }],
        files: vec![
            Item { path: run.into(), program: true, link: None, pieces: vec![0] },
            Item { path: data.into(), program: false, link: None, pieces: vec![0] },
        ],
    };
    let packed = ruzstd::encoding::compress_to_vec(serde_json::to_vec(&list).unwrap().as_slice(), ruzstd::encoding::CompressionLevel::Fastest);
    let release = Release { build, list: "game.zst".into(), hash: hash(&packed), bytes: 8, load: 4, run: run.into(), notes: vec![] };
    let feed = Feed { format: 1, serial: build.into(), needs: 0, games: BTreeMap::from([(store.system.clone(), release.clone())]), launchers: BTreeMap::new(), place: None };
    let payload = serde_json::to_vec(&feed).unwrap();
    let envelope = Envelope { payload: BASE64.encode(&payload), signature: BASE64.encode(key.sign(&payload).to_bytes()) };
    let folder = store.builds().join(id(&release));
    fs::create_dir_all(&folder).unwrap();
    fs::write(folder.join(run), program).unwrap();
    fs::write(folder.join(data), program).unwrap();
    fs::write(store.builds().join(format!("{}.list", id(&release))), packed).unwrap();
    store.commit(&release, &envelope).unwrap();
}

#[test]
fn back_and_restore_keep_play_and_state_until_the_target_is_ready() {
    let root = tempfile::tempdir().unwrap();
    let key = SigningKey::from_bytes(&[7; 32]);
    let store = Store::new(root.path().into(), vec![key.verifying_key()], "test").unwrap();
    install(&store, &key, 72);
    install(&store, &key, 73);

    for (now, target) in [(73, 72), (72, 73)] {
        let old = store.previous().unwrap();
        assert_eq!(old.release.build, target);
        let state = store.root.join("state.json");
        let before = fs::read(&state).unwrap();
        for path in [store.builds().join(format!("{}.list", old.id)), old.folder.join("game.assets"), old.folder.join(&old.release.run)] {
            let original = fs::read(&path).unwrap();
            if path == old.folder.join(&old.release.run) {
                let mut changed = original.clone();
                changed[0] ^= 1;
                fs::write(&path, changed).unwrap();
            } else {
                fs::remove_file(&path).unwrap();
            }

            #[cfg(all(feature = "launcher", feature = "sample"))]
            check_launcher(&store, now, target);
            let error = store.go_back().unwrap_err();
            assert_eq!(error.kind, Kind::UnavailableBuild);
            assert_ne!(error.help().0, Help::Repair);
            assert!(error.sentence(true).contains("still play"));
            assert_eq!(fs::read(&state).unwrap(), before, "including the suppressed build");
            let current = store.current().unwrap();
            assert_eq!(current.release.build, now);
            store.ready(&current).unwrap();
            assert_eq!(store.previous().unwrap(), old);
            fs::write(path, original).unwrap();
        }
        assert_eq!(store.go_back().unwrap(), old);
        assert_eq!(store.current().unwrap(), old);
        assert_eq!(store.previous().unwrap().release.build, now);
    }
}

#[cfg(all(feature = "launcher", feature = "sample"))]
fn check_launcher(store: &Store, now: u32, target: u32) {
    use launcher::{engine::Engine, net::Net, view::{Action, Phase, View}};
    use std::time::{Duration, Instant};

    // Skip shortcut placement and startup downloads. Inspect the normal window after the job.
    let engine = Engine::start(store.clone(), Net::new("http://127.0.0.1:1").unwrap(), true, || {});
    engine.act(if target < now { Action::PlayPrevious(target) } else { Action::GoBack });
    let start = Instant::now();
    loop {
        let mut deck = engine.look();
        assert!(!deck.running && deck.phase != Phase::Starting, "unexpected Play");
        if deck.phase == Phase::Idle && deck.trouble.is_some() {
            assert_eq!(deck.trouble.as_ref().unwrap().kind, Kind::UnavailableBuild);
            assert_eq!((deck.installed, deck.previous), (Some(now), Some(target)));
            deck.leaving = false;
            let view = View::of(&deck);
            assert_eq!(view.main, Some(("Play".into(), Action::Play)));
            assert_ne!(view.second.as_ref().map(|b| b.1), Some(Action::Help(Help::Repair)));
            break;
        }
        assert!(start.elapsed() < Duration::from_secs(10), "{deck:?}");
        std::thread::sleep(Duration::from_millis(10));
    }
    engine.close();
}

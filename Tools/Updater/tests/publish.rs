use base64::{engine::general_purpose::STANDARD as BASE64, Engine};
use ed25519_dalek::{Signer, SigningKey};
use launcher::feed::{Envelope, FEED};
use std::{fs, io::Write, os::unix::fs::PermissionsExt, path::Path, process::{Command, Output, Stdio}};

fn new_key() -> SigningKey {
    let mut seed = [0; 32];
    getrandom::fill(&mut seed).unwrap();
    SigningKey::from_bytes(&seed)
}

fn feed(root: &Path, args: &[&str], key: &[u8]) -> Output {
    let mut child = Command::new(env!("CARGO_BIN_EXE_publish")).current_dir(root)
        .args(["feed", "--changes", "changes", "--out", "out"]).args(args)
        .stdin(Stdio::piped()).stderr(Stdio::piped()).spawn().unwrap();
    writeln!(child.stdin.take().unwrap(), "{}", BASE64.encode(key)).unwrap();
    child.wait_with_output().unwrap()
}

#[test]
fn signer_must_sign_the_exact_feed_before_any_write() {
    let dir = tempfile::tempdir().unwrap();
    let root = dir.path();
    let seed = new_key();
    let public = seed.verifying_key();
    fs::create_dir_all(root.join("game/Test_Data")).unwrap();
    fs::write(root.join("game/Test.exe"), b"MZtest").unwrap();
    fs::write(root.join("changes"), "1234\n- Test").unwrap();
    // An existing feed ahead of the clock fixes the next serial for both runs.
    let prior = br#"{"format":1,"serial":4102444800,"needs":0,"games":{}}"#;
    let envelope = Envelope { payload: BASE64.encode(prior), signature: BASE64.encode(seed.sign(prior).to_bytes()) };
    fs::create_dir(root.join("out")).unwrap();
    fs::write(root.join("out").join(FEED), serde_json::to_vec(&envelope).unwrap()).unwrap();
    let args = ["--windows", "game", "--build", "1234", "--launcher-windows", "game/Test.exe", "--sample", "yes"];
    let result = feed(root, &args, seed.as_bytes());
    assert!(result.status.success(), "{result:?}");
    let expected = fs::read(root.join("out").join(FEED)).unwrap();
    let signed: Envelope = serde_json::from_slice(&expected).unwrap();
    let payload = BASE64.decode(&signed.payload).unwrap();
    fs::write(root.join("payload"), &payload).unwrap();
    fs::rename(root.join("out"), root.join("local")).unwrap();
    let signer = |script: &str| {
        let program = root.join("signer");
        fs::write(&program, format!("#!/bin/sh\n{script}\n")).unwrap();
        fs::set_permissions(&program, fs::Permissions::from_mode(0o700)).unwrap();
        feed(root, &[&args[..], &["--signer", "./signer"]].concat(), public.as_bytes())
    };
    let wrong = new_key();
    for (script, reason) in [
        ("exit 7".into(), "Signer failed"),
        ("cat >/dev/null; echo bad".into(), "one base64"),
        (format!("cat >/dev/null; echo {}", BASE64.encode(wrong.sign(&payload).to_bytes())), "invalid signature"),
        ("sleep 60".into(), "timed out after 30 seconds"),
    ] {
        let result = signer(&script);
        assert!(!result.status.success() && String::from_utf8_lossy(&result.stderr).contains(reason), "{result:?}");
        assert!(!root.join("out").exists());
    }
    fs::create_dir(root.join("out")).unwrap();
    fs::write(root.join("out").join(FEED), serde_json::to_vec(&envelope).unwrap()).unwrap();
    let result = signer(&format!("cmp -s payload - && echo {}", signed.signature));
    assert!(result.status.success(), "{result:?}");
    assert!(fs::read(root.join("out").join(FEED)).unwrap() == expected);
}

#[cfg(target_os = "macos")]
#[test]
fn mac_archive_matches_ditto_and_keeps_the_signature() {
    use std::os::unix::fs::symlink;
    fn compare(a: &Path, b: &Path) {
        let meta = a.symlink_metadata().unwrap();
        let other = b.symlink_metadata().unwrap();
        assert_eq!(meta.permissions().mode(), other.permissions().mode(), "{a:?}");
        if meta.is_symlink() {
            assert_eq!(fs::read_link(a).unwrap(), fs::read_link(b).unwrap());
        } else if meta.is_dir() {
            assert_eq!(fs::read_dir(a).unwrap().count(), fs::read_dir(b).unwrap().count());
            for entry in fs::read_dir(a).unwrap() {
                let entry = entry.unwrap();
                compare(&entry.path(), &b.join(entry.file_name()));
            }
        } else { assert!(fs::read(a).unwrap() == fs::read(b).unwrap(), "{a:?}"); }
    }
    let dir = tempfile::tempdir().unwrap();
    let root = dir.path();
    let run = |tool: &str, args: &[&str]| {
        assert!(Command::new(tool).current_dir(root).args(args).status().unwrap().success());
    };
    let contents = root.join("input/Heliopause.app/Contents");
    fs::create_dir_all(contents.join("MacOS")).unwrap();
    fs::create_dir_all(contents.join("Resources/empty")).unwrap();
    fs::copy("/usr/bin/true", contents.join("MacOS/Heliopause")).unwrap();
    fs::write(contents.join("Resources/text"), b"hello").unwrap();
    fs::set_permissions(contents.join("Resources/text"), fs::Permissions::from_mode(0o600)).unwrap();
    symlink("text", contents.join("Resources/link")).unwrap();
    fs::write(root.join("changes"), "1234\n- Test").unwrap();
    let app = "input/Heliopause.app";
    let plist = "input/Heliopause.app/Contents/Info.plist";
    fs::write(root.join(plist), r#"<plist version="1.0"><dict>
        <key>CFBundleIdentifier</key><string>test.launcher</string>
        <key>CFBundlePackageType</key><string>APPL</string>
        <key>CFBundleExecutable</key><string>Heliopause</string>
        <key>CFBundleVersion</key><string>1234</string>
        </dict></plist>"#).unwrap();
    let key = new_key();
    for format in ["xml1", "binary1"] {
        run("/usr/bin/plutil", &["-convert", format, plist]);
        run("/usr/bin/codesign", &["--force", "-s", "-", app]);
        let result = feed(root, &["--mac", app, "--launcher-mac", app, "--sample", "yes"], key.as_bytes());
        assert!(result.status.success(), "{result:?}");
    }
    run("/usr/bin/ditto", &["-c", "-k", "--keepParent", app, "reference.zip"]);
    run("/usr/bin/ditto", &["-x", "-k", "reference.zip", "reference"]);
    run("/usr/bin/ditto", &["-x", "-k", "out/Heliopause-Mac.zip", "unpacked"]);
    run("/usr/bin/codesign", &["--verify", "--deep", "--strict", "unpacked/Heliopause.app"]);
    compare(&root.join("reference"), &root.join("unpacked"));
}

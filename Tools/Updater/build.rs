// Address and key are fixed at build time. A launcher without them only runs with the feature "sample".
fn main() {
    println!("cargo:rerun-if-env-changed=FEED_URL");
    println!("cargo:rerun-if-env-changed=PUBLIC_KEY");
    println!("cargo:rerun-if-env-changed=SOURCE_DATE_EPOCH");
    println!("cargo:rerun-if-changed=assets");
    println!("cargo:rerun-if-changed=windows");
    // A feed must not predate the launcher source, but a trial build is newer than the public feed.
    let built = match std::env::var("SOURCE_DATE_EPOCH") {
        Err(std::env::VarError::NotPresent) => std::time::SystemTime::now().duration_since(std::time::UNIX_EPOCH).unwrap().as_secs(),
        Ok(value) if value.bytes().all(|b| b.is_ascii_digit()) =>
            value.parse::<u64>().expect("SOURCE_DATE_EPOCH must be whole seconds since 1970"),
        _ => panic!("SOURCE_DATE_EPOCH must be whole seconds since 1970"),
    };
    println!("cargo:rustc-env=BUILT={built}");
    println!("cargo:rustc-env=KIND={}", if std::env::var("CARGO_FEATURE_SAMPLE").is_ok() { "SAMPLE" } else { "REAL" });
    let system = std::env::var("CARGO_CFG_TARGET_OS").unwrap();
    if system == "windows" {
        let out = std::env::var("OUT_DIR").unwrap();
        let arch = std::env::var("CARGO_CFG_TARGET_ARCH").unwrap();
        let number = std::env::var("CARGO_PKG_VERSION_MAJOR").unwrap();
        let object = format!("{out}/resource.o");
        let done = std::process::Command::new(format!("{arch}-w64-mingw32-windres"))
            .args(["windows/launcher.rc", "-O", "coff", "-o", &object, &format!("-DNUMBER={number}")])
            .status().expect("llvm-mingw has to be on the PATH, see README.md");
        assert!(done.success(), "windres failed");
        println!("cargo:rustc-link-arg-bins={object}");
        // Libraries of Windows only come from its own folder, never from the folder for downloads this program lies in.
        println!("cargo:rustc-link-arg-bins=-Wl,--dependent-load-flag=0x800");
    }
}

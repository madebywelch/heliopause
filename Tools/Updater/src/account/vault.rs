//! Per-issuer launcher item. The game owns a different grant and service name.
#[cfg(target_os = "macos")]
mod mac {
    use base64::{engine::general_purpose::STANDARD, Engine};
    use std::{io::Write, process::{Command, Stdio}};

    // As in CrewAccount, the Apple-signed tool owns the item across ad hoc updates.
    fn run(issuer: &str, verb: &str, extra: &str) -> Option<(i32, String)> {
        let line = format!("{verb} -s com.madebywelch.heliopause.launcher.refresh -a {} {extra}\n", STANDARD.encode(issuer));
        if line.len() > 4095 { return None; }
        let mut child = Command::new("/usr/bin/security").args(["-i", "-q"])
            .stdin(Stdio::piped()).stdout(Stdio::piped()).stderr(Stdio::null()).spawn().ok()?;
        child.stdin.take()?.write_all(line.as_bytes()).ok()?;
        let out = child.wait_with_output().ok()?;
        Some((out.status.code()?, String::from_utf8(out.stdout).ok()?))
    }

    pub fn load(issuer: &str) -> Option<String> {
        let (0, text) = run(issuer, "find-generic-password", "-w")? else { return None };
        String::from_utf8(STANDARD.decode(text.trim()).ok()?).ok().filter(|s| !s.is_empty())
    }

    pub fn save(issuer: &str, token: &str) -> bool {
        matches!(run(issuer, "add-generic-password", &format!("-U -w {}", STANDARD.encode(token))), Some((0, _)))
    }

    pub fn clear(issuer: &str) -> bool {
        matches!(run(issuer, "delete-generic-password", ""), Some((0 | 44, _)))
    }
}
#[cfg(target_os = "macos")]
pub use mac::*;

#[cfg(windows)]
mod win {
    use windows_sys::Win32::{Foundation::{GetLastError, ERROR_NOT_FOUND}, Security::Credentials::*};

    fn target(issuer: &str) -> Vec<u16> {
        format!("Heliopause/launcher/refresh/{issuer}\0").encode_utf16().collect()
    }

    pub fn load(issuer: &str) -> Option<String> {
        let mut item = std::ptr::null_mut();
        unsafe {
            if CredReadW(target(issuer).as_ptr(), CRED_TYPE_GENERIC, 0, &mut item) == 0 { return None; }
            let blob = (*item).CredentialBlob;
            let len = (*item).CredentialBlobSize as usize;
            let result = if !blob.is_null() && (1..=2560).contains(&len) {
                String::from_utf8(std::slice::from_raw_parts(blob, len).to_vec()).ok()
            } else { None };
            CredFree(item.cast());
            result
        }
    }

    pub fn save(issuer: &str, token: &str) -> bool {
        if token.len() > 2560 { return false; }
        let mut name = target(issuer);
        let item = CREDENTIALW {
            Type: CRED_TYPE_GENERIC, TargetName: name.as_mut_ptr(),
            CredentialBlobSize: token.len() as u32, CredentialBlob: token.as_ptr().cast_mut(),
            Persist: CRED_PERSIST_LOCAL_MACHINE, ..Default::default()
        };
        unsafe { CredWriteW(&item, 0) != 0 }
    }

    pub fn clear(issuer: &str) -> bool {
        unsafe { CredDeleteW(target(issuer).as_ptr(), CRED_TYPE_GENERIC, 0) != 0 || GetLastError() == ERROR_NOT_FOUND }
    }
}
#[cfg(windows)]
pub use win::*;

use super::{now, wrong_clock, Head};
use crate::trouble::{Kind, Trouble};
use std::{ffi::c_void, io::{self, Read}, sync::{atomic::{AtomicU32, Ordering::Relaxed}, Arc}, time::{Duration, Instant}};
use windows::{core::{w, HSTRING, PCWSTR}, Win32::Networking::WinHttp::*};

/// Every handle of WinHTTP is closed the same way.
struct Handle(*mut c_void);
unsafe impl Send for Handle {}
unsafe impl Sync for Handle {}
impl Drop for Handle { fn drop(&mut self) { unsafe { let _ = WinHttpCloseHandle(self.0); } } }
impl Handle {
    fn new(raw: *mut c_void) -> Result<Handle, Trouble> { if raw.is_null() { Err(sort(windows::core::Error::from_win32())) } else { Ok(Handle(raw)) } }
}

#[derive(Clone)]
pub struct Line(Arc<Handle>);

/// Why the last certificate was refused. WinHTTP says it only on the side.
static REFUSED: AtomicU32 = AtomicU32::new(0);
unsafe extern "system" fn told(_: *mut c_void, _: usize, status: u32, what: *mut c_void, length: u32) {
    if status == WINHTTP_CALLBACK_STATUS_SECURE_FAILURE && length >= 4 && !what.is_null() { REFUSED.store(*(what as *const u32), Relaxed); }
}

impl Line {
    pub fn new(_here: bool) -> Result<Line, Trouble> {
        unsafe {
            let session = Handle::new(WinHttpOpen(w!("HeliopauseLauncher"), WINHTTP_ACCESS_TYPE_AUTOMATIC_PROXY, PCWSTR::null(), PCWSTR::null(), 0))?;
            WinHttpSetTimeouts(session.0, 10_000, 15_000, 30_000, 20_000).map_err(sort)?;
            WinHttpSetStatusCallback(session.0, Some(told), WINHTTP_CALLBACK_FLAG_SECURE_FAILURE, 0);
            Ok(Line(Arc::new(session)))
        }
    }

    /// Follows redirects, but never from https to http. That is how WinHTTP is made.
    /// `patience` is the time for everything after the head.
    pub fn get(&self, address: &str, heads: &[(&str, &str)], patience: Duration) -> Result<(Head, impl Read), Trouble> {
        let secure = address.starts_with("https://");
        let rest = address.split_once("://").map_or("", |a| a.1);
        let (host, path) = rest.split_once('/').unwrap_or((rest, ""));
        let (host, port) = match host.rsplit_once(':') { Some((h, p)) => (h, p.parse().unwrap_or(0)), None => (host, if secure { 443 } else { 80 }) };
        unsafe {
            let link = Handle::new(WinHttpConnect(self.0 .0, &HSTRING::from(host), port, 0))?;
            let request = Handle::new(WinHttpOpenRequest(link.0, w!("GET"), &HSTRING::from(format!("/{path}")), PCWSTR::null(), PCWSTR::null(), std::ptr::null(),
                if secure { WINHTTP_FLAG_SECURE } else { WINHTTP_OPEN_REQUEST_FLAGS(0) }))?;
            let head: Vec<u16> = heads.iter().map(|(name, value)| format!("{name}: {value}\r\n")).collect::<String>().encode_utf16().collect();
            REFUSED.store(0, Relaxed);
            WinHttpSendRequest(request.0, Some(&head), None, 0, 0, 0).map_err(sort)?;
            WinHttpReceiveResponse(request.0, std::ptr::null_mut()).map_err(sort)?;
            let (mut status, mut size) = (0u32, 4u32);
            WinHttpQueryHeaders(request.0, WINHTTP_QUERY_STATUS_CODE | WINHTTP_QUERY_FLAG_NUMBER, PCWSTR::null(), Some((&mut status as *mut u32).cast()), &mut size, std::ptr::null_mut()).map_err(sort)?;
            let text = |what: u32| {
                let (mut line, mut size) = ([0u16; 256], 512u32);
                WinHttpQueryHeaders(request.0, what, PCWSTR::null(), Some(line.as_mut_ptr().cast()), &mut size, std::ptr::null_mut()).ok().map(|_| String::from_utf16_lossy(&line[..size as usize / 2]))
            };
            let number = |what: u32| text(what).and_then(|v| v.trim().parse::<u64>().ok());
            let head = Head { status: status as u16, length: number(WINHTTP_QUERY_CONTENT_LENGTH), range: text(WINHTTP_QUERY_CONTENT_RANGE),
                kind: text(WINHTTP_QUERY_CONTENT_TYPE).unwrap_or_default().to_lowercase(), wait: number(WINHTTP_QUERY_RETRY_AFTER).unwrap_or(0) };
            WinHttpSetTimeouts(request.0, 10_000, 10_000, 30_000, patience.as_millis() as i32).map_err(sort)?;
            Ok((head, Body { request, _link: link, end: Instant::now() + patience }))
        }
    }
}

/// The request goes before the connection it lives on.
struct Body { request: Handle, _link: Handle, end: Instant }
impl Read for Body {
    fn read(&mut self, into: &mut [u8]) -> io::Result<usize> {
        if Instant::now() > self.end { return Err(io::ErrorKind::TimedOut.into()); }
        let mut read = 0u32;
        unsafe { WinHttpReadData(self.request.0, into.as_mut_ptr().cast(), into.len().min(1 << 20) as u32, &mut read) }.map_err(|e| io::Error::other(sort(e).detail))?;
        Ok(read as usize)
    }
}

fn sort(error: windows::core::Error) -> Trouble {
    let code = error.code().0 as u32 & 0xffff;
    let refused = REFUSED.load(Relaxed);
    let kind = match code {
        12007 => Kind::Offline,
        12037 => Kind::Clock,
        12175 if refused & WINHTTP_CALLBACK_STATUS_FLAG_CERT_DATE_INVALID != 0 => Kind::Clock,
        12157 | 12175 if wrong_clock(now()) => Kind::Clock,
        // Somebody else answers in our name: a network that shows its login page, or one that reads along.
        12175 if refused & (WINHTTP_CALLBACK_STATUS_FLAG_INVALID_CA | WINHTTP_CALLBACK_STATUS_FLAG_CERT_CN_INVALID) != 0 => Kind::Login,
        _ => Kind::NoAnswer,
    };
    Trouble::new(kind, format!("WinHTTP {code}, certificate {refused:#x}: {}", error.message()))
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn a_wrong_date_is_told_from_a_wrong_certificate() {
        let error = |code: u32| windows::core::Error::from_hresult(windows::core::HRESULT(0x8007_0000u32 as i32 | code as i32));
        REFUSED.store(WINHTTP_CALLBACK_STATUS_FLAG_CERT_DATE_INVALID, Relaxed);
        assert_eq!(sort(error(12175)).kind, Kind::Clock);
        REFUSED.store(WINHTTP_CALLBACK_STATUS_FLAG_INVALID_CA, Relaxed);
        assert_eq!(sort(error(12175)).kind, Kind::Login);
        assert_eq!(sort(error(12007)).kind, Kind::Offline);
        assert_eq!(sort(error(12037)).kind, Kind::Clock);
        assert!(wrong_clock(1_577_836_800) && !wrong_clock(now()));
    }
}

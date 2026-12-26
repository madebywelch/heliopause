import AppKit
import CryptoKit
import Foundation
import Darwin

private final class Meter: @unchecked Sendable {
    private let lock = NSLock()
    private var values: [Double] = []
    func record(_ value: Double) { lock.withLock { values.append(value) } }
    var complete: Bool {
        lock.withLock {
            values.contains { $0 > 0 && $0 < 0.90 } && values == values.sorted() && values.last == 1
        }
    }
}

@main
struct LauncherTests {
    static func require(_ value: Bool, _ label: String) throws {
        if !value { throw UpdateFailure("Failed: \(label)") }
        print("PASS \(label)")
    }

    static func rejected(_ label: String, _ operation: () async throws -> Void) async throws {
        do { try await operation() }
        catch { print("PASS rejected \(label)"); return }
        throw UpdateFailure("Unexpected success: \(label)")
    }

    static func main() async {
        do { try await run() }
        catch {
            FileHandle.standardError.write(Data((error.localizedDescription + "\n").utf8))
            exit(1)
        }
    }

    static func run() async throws {
        try await rejected("launch while a player is running") {
            _ = try PlayerBundle.launchConfiguration(isRunning: true)
        }
        let launch = try PlayerBundle.launchConfiguration(isRunning: false)
        try require(!launch.createsNewApplicationInstance && launch.activates,
                    "Play activates one instance")
        try require(launch.arguments == ["-screen-fullscreen", "0", "-screen-width", "1280", "-screen-height", "800"],
                    "Play overrides saved fullscreen with a 1280×800 window")
        let args = CommandLine.arguments
        let dir = URL(fileURLWithPath: args[1]).resolvingSymlinksInPath()
        let root = dir.deletingLastPathComponent().appendingPathComponent("Player Data")
        let slot = try PlayerBundle.reserveLaunch(cache: root)
        try await rejected("Play during Unity verification") {
            close(try PlayerBundle.reserveLaunch(cache: root))
        }
        close(slot)
        close(try PlayerBundle.reserveLaunch(cache: root))
        print("PASS launch permitted after verification releases the lock")
        let app = "Heliopause Launcher.app"
        let launcherPath = URL(fileURLWithPath: "/Applications").appendingPathComponent(app)
        try require(try LauncherCore.localFeed(for: launcherPath, root: root).path == root.path + "/Updates",
                    "installed launcher reads the per-user update feed")
        try require(try LauncherCore.localFeed(for: dir.appendingPathComponent(app), root: root).path == dir.path + "/Updates",
                    "portable launcher reads its sibling feed")
        let publicKey = args[2]
        let server = URL(string: args[3])!
        guard let target = Int(args[4]) else { throw UpdateFailure("Missing macOS build number.") }
        // A skipped release must restore the last installed player and its notes,
        // even if none of the intermediate builds ever reached this Mac.
        for prior in [8, 10, 15] {
            let isolated = root.appendingPathComponent("From-\(prior)")
            func feed(_ version: Int) throws -> LauncherCore {
                try LauncherCore(baseURL: dir.appendingPathComponent(String(version)), publicKey: publicKey, root: isolated)
            }
            func notes(_ version: Int) throws -> [String] {
                let source = dir.deletingLastPathComponent().appendingPathComponent(String(format: "Notes/%04d.txt", version))
                return try String(contentsOf: source, encoding: .utf8).components(separatedBy: "\n").filter { !$0.isEmpty }
            }
            let old = try feed(prior), latest = try feed(target)
            let original = try await old.install(old.check())
            let update = try await latest.install(latest.check())
            try require(try update.version == target && update.notes == notes(target) && latest.local().previous == original,
                        "direct \(prior) to \(target) upgrade with signed release notes")
            let saved = try latest.rollback()
            try require(try saved.current?.notes == notes(prior) && saved.previous == update &&
                        latest.playableURL().path.hasSuffix("Builds/\(prior)/Heliopause.app"),
                        "restored build \(prior) and its own notes")
            try require(try latest.rollback().current == update && latest.playableURL().path.hasSuffix("Builds/\(target)/Heliopause.app"),
                        "returned to \(target) without intermediate installs")
        }
        func client(_ feed: String, network: Bool = false, pin: String? = nil) throws -> LauncherCore {
            let source = (network ? server : dir).appendingPathComponent(feed)
            return try LauncherCore(baseURL: source, publicKey: pin ?? publicKey, root: root)
        }
        for endpoint in ["http://example.org/feed", "http://localhost/update", "ftp://127.0.0.1/",
                         "file://server/feed/", "https://secret:pw@example.org/"] {
            try await rejected(endpoint) {
                _ = try LauncherCore(baseURL: URL(string: endpoint)!, publicKey: publicKey, root: root)
            }
        }
        let first = try client("first"), second = try client("second", network: true)
        try require(first.local().current == nil, "empty install")
        try await rejected("play without install") { _ = try first.playableURL() }
        try await rejected("rollback without install") { _ = try first.rollback() }
        try await rejected("unrecognized publisher") {
            let other = Curve25519.Signing.PrivateKey().publicKey.rawRepresentation.base64EncodedString()
            _ = try await client("first", pin: other).check()
        }
        try await rejected("changed manifest") { _ = try await client("tampered").check() }
        try await rejected("changed notes with original signature") { _ = try await client("changed-notes").check() }
        try await rejected("redirect") { _ = try await client("redirect", network: true).check() }

        try await rejected("oversized network manifest") { _ = try await client("large", network: true).check() }
        let v4 = try await first.check()
        try require(v4.version == 4 && v4.name == "0.4" && v4.bytes > 0, "signed release fields")
        try require(v4.notes == ["Check the cockpit."], "trimmed notes from CRLF input")
        try require(try await client("reused").check().notes.isEmpty, "omitted notes default to empty")
        let localProgress = Meter()
        try await first.install(v4) { localProgress.record($0) }
        try require(localProgress.complete, "local copy progress")
        let old = try first.playableURL()
        try require(old.path.hasSuffix("Builds/4/Heliopause.app"), "local installation")
        try await first.install(v4)
        try require(first.local().previous == nil, "repeat installation is idempotent")
        let v5 = try await second.check()
        try require(v5.notes == ["Inspect the inventory.", "Use 6× magnification."], "ordered UTF-8 notes")
        let pointer = root.appendingPathComponent("installed.json")
        let before = try Data(contentsOf: pointer)
        try await rejected("feed changed after check") { try await second.install(v4) }
        try await rejected("conflicting release with same build number") { _ = try await client("reused").check() }
        let signingKey = try Curve25519.Signing.PrivateKey(rawRepresentation:
            Data(contentsOf: dir.deletingLastPathComponent().appendingPathComponent("keys/private.key")))
        var legacy = try JSONSerialization.jsonObject(with: JSONEncoder().encode(v4)) as! [String: Any]
        legacy.removeValue(forKey: "notes")
        let legacyPayload = try JSONSerialization.data(withJSONObject: legacy)
        let oldManifest = try SignedBuild(payload: legacyPayload, signature: signingKey.signature(for: legacyPayload))
        try require(try oldManifest.verified(with: signingKey.publicKey).notes.isEmpty,
                    "legacy signed manifest without notes")
        legacy["notes"] = ["one\ntwo"]
        let invalid = try JSONSerialization.data(withJSONObject: legacy)
        let badManifest = try SignedBuild(payload: invalid, signature: signingKey.signature(for: invalid))
        try await rejected("signed multiline note") { _ = try badManifest.verified(with: signingKey.publicKey) }
        for kind in ["mismatched", "unsigned"] {
            let folder = dir.appendingPathComponent(kind)
            let archive = folder.appendingPathComponent(v5.archive)
            let size = try archive.resourceValues(forKeys: [.fileSizeKey]).fileSize ?? 0
            let fake = try GameBuild(version: v5.version, name: v5.name, bytes: Int64(size),
                sha256: PlayerBundle.digest(archive), executableSHA256: v5.executableSHA256, notes: v5.notes)
            let data = try JSONEncoder().encode(fake)
            let envelope = try SignedBuild(payload: data, signature: signingKey.signature(for: data))
            try JSONEncoder().encode(envelope).write(to: folder.appendingPathComponent(PlayerBundle.feed))
        }
        for feed in ["corrupt", "truncated", "mismatched", "unsigned"] {
            let source = try client(feed)
            let release = try await source.check()
            try await rejected(feed+" archive") { try await source.install(release) }
            try require(try Data(contentsOf: pointer) == before && first.playableURL() == old,
                        "kept current build after "+feed)
        }
        let fd = open(root.appendingPathComponent(".install.lock").path, O_RDWR)
        try require(fd >= 0 && flock(fd, LOCK_EX | LOCK_NB) == 0, "hold writer lock")
        try await rejected("concurrent writer") { try await second.install(v5) }
        close(fd)
        let interrupted = Task {
            try await client("second").install(v5) { amount in
                if amount > 0 { withUnsafeCurrentTask { $0?.cancel() } }
            }
        }
        try await rejected("interruption during staging") { _ = try await interrupted.value }
        try require(try Data(contentsOf: pointer) == before, "interruption preserves pointer")
        let cancelled = Task {
            try await second.install(v5)
        }
        cancelled.cancel()
        try await rejected("cancelled update") { _ = try await cancelled.value }
        try require(try Data(contentsOf: pointer) == before, "cancellation preserves pointer")

        let remoteProgress = Meter()
        try await second.install(v5) { remoteProgress.record($0) }
        try require(remoteProgress.complete, "network download progress")
        try require(try second.playableURL().path.hasSuffix("Builds/5/Heliopause.app"),
                    "loopback download and staged upgrade")
        try require(try second.local().previous == v4, "rollback target retained")
        // Restore the prior pointer to model an exit after moving the new
        // verified directory but before atomically selecting that build.
        try before.write(to: pointer, options: .atomic)
        try require(try first.playableURL() == old, "orphan directory leaves old version playable")
        try await second.install(v5)
        try require(try second.local().current == v5, "verified orphan reused safely")
        try await rejected("remote downgrade") { _ = try await first.check() }
        let restored = try second.rollback()
        try require(try second.playableURL() == old && restored.newest == 5 && restored.previous == v5,
                    "atomic rollback with retained high-water mark")
        try require(try first.local().current?.notes == v4.notes && first.local().previous?.notes == v5.notes,
                    "rollback restores the original signed notes offline")
        try await rejected("downgrade after explicit rollback") { _ = try await first.check() }
        try await second.install(v5)
        let installed = try second.playableURL()
        let binary = installed.appendingPathComponent("Contents/MacOS/Heliopause")
        let output = try FileHandle(forWritingTo: binary)
        _ = try output.seekToEnd()
        try output.write(contentsOf: Data([0]))
        try output.close()
        try await rejected("altered installed executable") { _ = try second.playableURL() }
        _ = try second.rollback()
        try require(try second.playableURL() == old, "recover an intact app after installed corruption")
        try await rejected("rolling back to a corrupt executable") { _ = try second.rollback() }
        let debris = try FileManager.default.contentsOfDirectory(atPath: root.path).filter { $0.hasPrefix(".stage-") }
        try require(debris.isEmpty, "no abandoned staging directories")
    }
}

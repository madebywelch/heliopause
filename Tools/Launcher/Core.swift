import AppKit
import CryptoKit
import Darwin
import Foundation

struct UpdateFailure: LocalizedError {
    let errorDescription: String?
    init(_ message: String) { errorDescription = message }
}

struct GameBuild: Codable, Equatable, Sendable {
    let version: Int
    let name: String
    let bytes: Int64
    let sha256: String
    let executableSHA256: String
    let notes: [String]

    var archive: String { "Heliopause-\(version).zip" }
}

extension GameBuild {
    init(from decoder: Decoder) throws {
        let data = try decoder.container(keyedBy: CodingKeys.self)
        version = try data.decode(Int.self, forKey: .version)
        name = try data.decode(String.self, forKey: .name)
        bytes = try data.decode(Int64.self, forKey: .bytes)
        sha256 = try data.decode(String.self, forKey: .sha256)
        executableSHA256 = try data.decode(String.self, forKey: .executableSHA256)
        notes = try data.decodeIfPresent([String].self, forKey: .notes) ?? []
        if !notes.isEmpty { try Self.validateNotes(notes) }
    }

    static func validateNotes(_ lines: [String]) throws {
        guard (1...5).contains(lines.count) else {
            throw UpdateFailure("Provide one to five test notes, one per line.")
        }
        let links = try NSDataDetector(types: NSTextCheckingResult.CheckingType.link.rawValue)
        for (index, line) in lines.enumerated() {
            guard !line.isEmpty, line.count <= 110,
                  line == line.trimmingCharacters(in: .whitespaces),
                  line.rangeOfCharacter(from: .controlCharacters.union(.newlines)) == nil,
                  !line.contains("://"),
                  links.firstMatch(in: line, range: NSRange(line.startIndex..., in: line)) == nil else {
                throw UpdateFailure("Test note \(index + 1) must be plain text, 1 to 110 characters, without links or control characters.")
            }
        }
    }
}

struct LocalBuilds: Sendable {
    let current: GameBuild?
    let previous: GameBuild?
    var newest: Int { max(current?.version ?? 0, previous?.version ?? 0) }
}

// Sign the exact encoded bytes. Verification never depends on reserializing JSON.
struct SignedBuild: Codable, Sendable {
    let payload: Data
    let signature: Data

    func verified(with key: Curve25519.Signing.PublicKey) throws -> GameBuild {
        guard key.isValidSignature(signature, for: payload) else {
            throw UpdateFailure("The release signature is invalid.")
        }
        let build = try JSONDecoder().decode(GameBuild.self, from: payload)
        guard build.version > 0, !build.name.isEmpty, build.name.count <= 64,
              build.bytes > 0, build.bytes <= 32 * 1024 * 1024 * 1024,
              [build.sha256, build.executableSHA256].allSatisfy({ $0.count == 64 && $0.allSatisfy(\.isHexDigit) }) else {
            throw UpdateFailure("The release metadata is incomplete.")
        }
        return build
    }
}

enum PlayerBundle {
    #if LAUNCHER_TESTS
    static let identifier = "com.madebywelch.heliopause.fixture"
    #else
    static let identifier = "com.madebywelch.heliopause"
    #endif
    static let filename = "Heliopause.app"
    static let feed = "manifest.json"
    static let manifestLimit = 16 * 1024

    // Match Tools/Tests/verify.py. Hold the lock until Launch Services has
    // registered the player, when subsequent checks can see the running app.
    static func reserveLaunch(cache: URL = URL.cachesDirectory) throws -> Int32 {
        let folder = cache.appendingPathComponent(identifier)
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        let fd = open(folder.appendingPathComponent("verification.lock").path,
                      O_WRONLY | O_CREAT | O_NOFOLLOW | O_CLOEXEC, 0o600)
        guard fd >= 0 else { throw UpdateFailure("Cannot check for background builds.") }
        guard flock(fd, LOCK_EX | LOCK_NB) == 0 else {
            close(fd)
            throw UpdateFailure("A Heliopause build or check is running. Try Play again once it finishes.")
        }
        return fd
    }

    static func launchConfiguration(isRunning: Bool) throws -> NSWorkspace.OpenConfiguration {
        guard !isRunning else {
            throw UpdateFailure("Heliopause is already open. Quit it before starting another session.")
        }
        let configuration = NSWorkspace.OpenConfiguration()
        configuration.activates = true
        configuration.createsNewApplicationInstance = false
        // Older builds can restore native fullscreen from Unity's saved display preferences.
        configuration.arguments = ["-screen-fullscreen", "0", "-screen-width", "1280", "-screen-height", "800"]
        return configuration
    }

    static func run(_ command: String, _ arguments: [String]) throws {
        let task = Process()
        task.executableURL = URL(fileURLWithPath: command)
        task.arguments = arguments
        let errors = Pipe()
        task.standardError = errors
        try task.run()
        let detail = errors.fileHandleForReading.readDataToEndOfFile()
        task.waitUntilExit()
        if task.terminationStatus != 0 {
            throw UpdateFailure(String(decoding: detail.prefix(1024), as: UTF8.self)
                .trimmingCharacters(in: .whitespacesAndNewlines).nonEmpty ?? "Could not validate the game package.")
        }
    }

    static func digest(_ file: URL, expectedSize: Int64? = nil) throws -> String {
        let data = try FileHandle(forReadingFrom: file)
        defer { try? data.close() }
        if let expectedSize {
            guard try data.seekToEnd() == UInt64(expectedSize) else {
                throw UpdateFailure("The download size does not match the signed release.")
            }
            try data.seek(toOffset: 0)
        }
        var hash = SHA256()
        while let chunk = try data.read(upToCount: 1024 * 1024), !chunk.isEmpty {
            try Task.checkCancellation()
            hash.update(data: chunk)
        }
        return hash.finalize().map { String(format: "%02x", $0) }.joined()
    }

    static func inspect(_ app: URL, expecting build: GameBuild? = nil) throws -> (Int, String, String) {
        let contents = app.appendingPathComponent("Contents")
        let plist = contents.appendingPathComponent("Info.plist")
        guard app.lastPathComponent == filename,
              app.resolvingSymlinksInPath().path == app.standardizedFileURL.path,
              let info = try PropertyListSerialization.propertyList(from: Data(contentsOf: plist), format: nil)
                    as? [String: Any],
              info["CFBundleIdentifier"] as? String == identifier,
              info["CFBundlePackageType"] as? String == "APPL",
              let version = info["CFBundleVersion"] as? String, let number = Int(version), number > 0,
              let name = info["CFBundleShortVersionString"] as? String, !name.isEmpty,
              let executable = info["CFBundleExecutable"] as? String, !executable.isEmpty,
              !executable.contains("/"), executable != ".", executable != ".." else {
            throw UpdateFailure("Expected a signed Heliopause.app with a numeric build number.")
        }
        let binary = contents.appendingPathComponent("MacOS").appendingPathComponent(executable)
        guard binary.resolvingSymlinksInPath().path == binary.standardizedFileURL.path,
              FileManager.default.isExecutableFile(atPath: binary.path) else {
            throw UpdateFailure("The game executable is missing or invalid.")
        }
        try run("/usr/bin/codesign", ["--verify", "--deep", "--strict", app.path])
        // The embedded code signature binds the resource seal and Info.plist.
        // Pin the signed executable as well, including for ad hoc development builds.
        let sha = try digest(binary)
        if let build, build.version != number || build.name != name || build.executableSHA256 != sha {
            throw UpdateFailure("The installed game does not match the signed build.")
        }
        return (number, name, sha)
    }
}

private extension String {
    var nonEmpty: String? { isEmpty ? nil : self }
}

private final class FeedTransfer: NSObject, URLSessionDownloadDelegate, @unchecked Sendable {
    private let source: URL
    private let limit: Int64
    private let progress: @Sendable (Double) -> Void
    private let lock = NSLock()
    private var task: URLSessionDownloadTask?
    private var completion: CheckedContinuation<URL, Error>?
    private var result: Result<URL, Error>?

    init(source: URL, limit: Int64, progress: @escaping @Sendable (Double) -> Void) {
        self.source = source
        self.limit = limit
        self.progress = progress
    }

    // URLSession's async convenience download bypasses the byte callbacks.
    // Use a delegate task so unknown-length responses are bounded during I/O.
    // The delegate queue is serial. Only cancellation races task creation.
    func receive(on session: URLSession) async throws -> URL {
        try await withTaskCancellationHandler {
            try await withCheckedThrowingContinuation { completion in
                self.completion = completion
                let request = session.downloadTask(with: source)
                lock.withLock { task = request }
                if Task.isCancelled { request.cancel() }
                else { request.resume() }
            }
        } onCancel: {
            let request = self.lock.withLock { self.task }
            request?.cancel()
        }
    }

    func urlSession(_ session: URLSession, task: URLSessionTask,
                    willPerformHTTPRedirection response: HTTPURLResponse, newRequest request: URLRequest,
                    completionHandler: @escaping (URLRequest?) -> Void) {
        completionHandler(nil)
    }

    func urlSession(_ session: URLSession, downloadTask: URLSessionDownloadTask,
                    didWriteData bytesWritten: Int64, totalBytesWritten: Int64, totalBytesExpectedToWrite: Int64) {
        if totalBytesWritten > limit || totalBytesExpectedToWrite > limit {
            result = .failure(UpdateFailure("The download exceeded its permitted size."))
            downloadTask.cancel()
        } else {
            progress(Double(totalBytesWritten) / Double(limit))
        }
    }

    func urlSession(_ session: URLSession, downloadTask: URLSessionDownloadTask,
                    didFinishDownloadingTo location: URL) {
        guard result == nil else { return }
        result = Result {
            guard let http = downloadTask.response as? HTTPURLResponse, http.statusCode == 200,
                  http.url == source else {
                throw UpdateFailure("Cannot retrieve \(source.lastPathComponent) from the configured feed.")
            }
            let temp = FileManager.default.temporaryDirectory.appendingPathComponent(UUID().uuidString)
            try FileManager.default.moveItem(at: location, to: temp)
            return temp
        }
    }

    func urlSession(_ session: URLSession, task: URLSessionTask, didCompleteWithError error: Error?) {
        lock.withLock { self.task = nil }
        if let error, case .success(let url) = result {
            try? FileManager.default.removeItem(at: url)
            result = .failure(error)
        }
        completion?.resume(with: result ?? .failure(error ?? UpdateFailure("The transfer did not complete.")))
        completion = nil
    }
}

struct LauncherCore: Sendable {
    private struct State: Codable {
        var current: SignedBuild?
        var previous: SignedBuild?
    }

    let baseURL: URL
    let root: URL
    private let key: Curve25519.Signing.PublicKey
    private var files: FileManager { .default }
    private var pointer: URL { root.appendingPathComponent("installed.json") }

    private static func defaultRoot() throws -> URL {
        try FileManager.default.url(for: .applicationSupportDirectory, in: .userDomainMask,
                                    appropriateFor: nil, create: true)
            .appendingPathComponent("Heliopause Launcher", isDirectory: true)
    }

    // Keep the feed out of the shared Applications directory. Development
    // bundles still read the portable Updates directory beside the launcher.
    static func localFeed(for app: URL, root: URL? = nil) throws -> URL {
        let parent = app.deletingLastPathComponent()
        let locations = FileManager.default.urls(for: .applicationDirectory, in: [.localDomainMask, .userDomainMask])
        let installed = locations.contains { $0.standardizedFileURL.path == parent.standardizedFileURL.path }
        let base = installed ? try (root ?? defaultRoot()) : parent
        return base.appendingPathComponent("Updates", isDirectory: true)
    }

    init(baseURL: URL, publicKey: String, root: URL? = nil) throws {
        guard let data = Data(base64Encoded: publicKey) else {
            throw UpdateFailure("The launcher needs a valid release public key.")
        }
        key = try Curve25519.Signing.PublicKey(rawRepresentation: data)
        let host = baseURL.host ?? ""
        var permitted = baseURL.scheme == "https" && !host.isEmpty ||
            baseURL.isFileURL && (host.isEmpty || host == "localhost") && baseURL.path.hasPrefix("/")
        #if LAUNCHER_TESTS
        permitted = permitted || (baseURL.scheme == "http" && host == "127.0.0.1")
        #endif
        guard permitted, baseURL.user == nil, baseURL.password == nil,
              baseURL.fragment == nil, baseURL.query == nil else {
            throw UpdateFailure("Choose a trusted local folder or an HTTPS feed.")
        }
        self.baseURL = baseURL
        let home = try root ?? Self.defaultRoot()
        guard home.isFileURL else { throw UpdateFailure("The install folder must be local.") }
        try FileManager.default.createDirectory(at: home, withIntermediateDirectories: true)
        self.root = home.resolvingSymlinksInPath()
    }

    var isRunning: Bool {
        !NSRunningApplication.runningApplications(withBundleIdentifier: PlayerBundle.identifier).isEmpty
    }

    private func stopped() throws {
        if isRunning { throw UpdateFailure("Quit Heliopause before changing builds.") }
    }

    private func writer() throws -> Int32 {
        let fd = open(root.appendingPathComponent(".install.lock").path, O_RDWR | O_CREAT | O_NOFOLLOW, 0o600)
        guard fd >= 0 else { throw UpdateFailure("Cannot open the install lock.") }
        guard flock(fd, LOCK_EX | LOCK_NB) == 0 else {
            close(fd)
            throw UpdateFailure("Another update is in progress.")
        }
        return fd
    }

    private func readState() throws -> State {
        guard files.fileExists(atPath: pointer.path) else { return State() }
        return try JSONDecoder().decode(State.self, from: Data(contentsOf: pointer))
    }

    private func local(_ state: State) throws -> LocalBuilds {
        try LocalBuilds(current: state.current?.verified(with: key), previous: state.previous?.verified(with: key))
    }

    func local() throws -> LocalBuilds { try local(readState()) }

    private func commit(_ state: State) throws {
        try Task.checkCancellation()
        try stopped()
        try JSONEncoder().encode(state).write(to: pointer, options: .atomic)
    }

    private func folder(_ build: GameBuild) -> URL {
        root.appendingPathComponent("Builds/\(build.version)", isDirectory: true)
    }

    private func validate(_ build: GameBuild) throws -> URL {
        let app = folder(build).appendingPathComponent(PlayerBundle.filename)
        _ = try PlayerBundle.inspect(app, expecting: build)
        return app
    }

    func playableURL() throws -> URL {
        guard let current = try local().current else { throw UpdateFailure("Install Heliopause first.") }
        return try validate(current)
    }

    @discardableResult
    func rollback() throws -> LocalBuilds {
        let fd = try writer()
        defer { close(fd) }
        try stopped()
        let state = try readState()
        guard let previous = try local(state).previous else {
            throw UpdateFailure("No previous installation is available.")
        }
        _ = try validate(previous)
        let next = State(current: state.previous, previous: state.current)
        try commit(next)
        return try local(next)
    }

    // Each remote request uses a fresh session. No credentials, cookies,
    // cached responses or redirects to another transport or origin.
    private func download(_ source: URL, limit: Int64,
                          progress: @escaping @Sendable (Double) -> Void) async throws -> URL {
        let config = URLSessionConfiguration.ephemeral
        config.urlCredentialStorage = nil
        config.httpCookieStorage = nil
        config.urlCache = nil
        config.timeoutIntervalForRequest = 45
        config.timeoutIntervalForResource = 3600
        let delegate = FeedTransfer(source: source, limit: limit, progress: progress)
        let session = URLSession(configuration: config, delegate: delegate, delegateQueue: nil)
        defer { session.finishTasksAndInvalidate() }
        return try await delegate.receive(on: session)
    }

    private func manifest() async throws -> SignedBuild {
        let source = baseURL.appendingPathComponent(PlayerBundle.feed)
        let limit = PlayerBundle.manifestLimit
        let url = try await source.isFileURL ? source : download(source, limit: Int64(limit)) { _ in }
        defer { if !source.isFileURL { try? files.removeItem(at: url) } }
        let file = try FileHandle(forReadingFrom: url)
        defer { try? file.close() }
        guard let data = try file.read(upToCount: limit + 1), data.count <= limit else {
            throw UpdateFailure("Expected a small signed release manifest.")
        }
        return try JSONDecoder().decode(SignedBuild.self, from: data)
    }

    private func authorize(_ signed: SignedBuild, state: State) throws -> GameBuild {
        let offer = try signed.verified(with: key)
        let saved = try local(state)
        guard offer.version >= saved.newest else {
            throw UpdateFailure("The feed offers an older build. Use rollback to switch installed versions.")
        }
        for item in [saved.current, saved.previous].compactMap({ $0 }) {
            if item.version == offer.version && item != offer {
                throw UpdateFailure("This build number already identifies a different release.")
            }
        }
        return offer
    }

    func check() async throws -> GameBuild {
        let signed = try await manifest()
        return try authorize(signed, state: readState())
    }

    private func fetch(_ build: GameBuild, to destination: URL,
                       progress: @escaping @Sendable (Double) -> Void) async throws {
        let source = baseURL.appendingPathComponent(build.archive)
        if source.isFileURL {
            let input = try FileHandle(forReadingFrom: source)
            defer { try? input.close() }
            try Data().write(to: destination, options: .withoutOverwriting)
            let output = try FileHandle(forWritingTo: destination)
            defer { try? output.close() }
            var copied: Int64 = 0
            while let data = try input.read(upToCount: 1024 * 1024), !data.isEmpty {
                try Task.checkCancellation()
                copied += Int64(data.count)
                guard copied <= build.bytes else { throw UpdateFailure("The archive exceeds its signed size.") }
                try output.write(contentsOf: data)
                progress(Double(copied) / Double(build.bytes) * 0.84)
            }
        } else {
            let temp = try await download(source, limit: build.bytes) { progress($0 * 0.84) }
            defer { try? files.removeItem(at: temp) }
            try files.moveItem(at: temp, to: destination)
        }
        guard try PlayerBundle.digest(destination, expectedSize: build.bytes) == build.sha256 else {
            throw UpdateFailure("The archive failed its SHA-256 integrity check.")
        }
        progress(0.90)
    }

    @discardableResult
    func install(_ build: GameBuild, progress: @escaping @Sendable (Double) -> Void = { _ in }) async throws -> GameBuild {
        let fd = try writer()
        defer { close(fd) }
        try stopped()
        let state = try readState()
        let signed = try await manifest()
        guard try authorize(signed, state: state) == build else {
            throw UpdateFailure("The release changed. Check again before installing.")
        }
        let final = folder(build)
        if !files.fileExists(atPath: final.path) {
            let staging = root.appendingPathComponent(".stage-\(UUID().uuidString)", isDirectory: true)
            let payload = staging.appendingPathComponent("payload", isDirectory: true)
            try files.createDirectory(at: staging, withIntermediateDirectories: false, attributes: [.posixPermissions: 0o700])
            defer { try? files.removeItem(at: staging) }
            let zip = staging.appendingPathComponent(build.archive)
            try await fetch(build, to: zip, progress: progress)
            try Task.checkCancellation()
            try files.createDirectory(at: payload, withIntermediateDirectories: false)
            try PlayerBundle.run("/usr/bin/ditto", ["-x", "-k", zip.path, payload.path])
            progress(0.95)
            _ = try PlayerBundle.inspect(payload.appendingPathComponent(PlayerBundle.filename), expecting: build)
            try Task.checkCancellation()
            try stopped()
            let builds = final.deletingLastPathComponent()
            try files.createDirectory(at: builds, withIntermediateDirectories: true)
            guard builds.resolvingSymlinksInPath().path == builds.path else {
                throw UpdateFailure("Choose an install directory without redirected build folders.")
            }
            try files.moveItem(at: payload, to: final)
        } else {
            // Recover a verified build left by a previous interrupted commit.
            _ = try validate(build)
        }
        if try local(state).current != build {
            try commit(State(current: signed, previous: state.current))
        }
        progress(1)
        return build
    }
}

import SwiftUI
import AppKit

extension GameBuild {
    var number: String { String(format: "%04d", version) }
}

@MainActor
final class FlightDeck: ObservableObject {
    @Published private(set) var installed = LocalBuilds(current: nil, previous: nil)
    @Published private(set) var offer: GameBuild?
    @Published private(set) var status = "Checking for updates"
    @Published private(set) var progress: Double?
    @Published private(set) var failure: String?
    @Published private(set) var busy = false
    @Published private(set) var gameOpen = false
    @Published private(set) var quitting = false
    let core: LauncherCore

    init(bundle: Bundle = .main, root: URL? = nil) throws {
        guard let pin = bundle.object(forInfoDictionaryKey: "ReleasePublicKey") as? String else {
            throw UpdateFailure("Missing release verification key. Reinstall the launcher.")
        }
        let url: URL
        if let address = bundle.object(forInfoDictionaryKey: "ReleaseFeed") as? String {
            guard let remote = URL(string: address), remote.scheme == "https" else {
                throw UpdateFailure("The release service requires HTTPS.")
            }
            url = remote
        } else {
            url = try LauncherCore.localFeed(for: bundle.bundleURL, root: root)
        }
        core = try LauncherCore(baseURL: url, publicKey: pin, root: root)
        gameOpen = core.isRunning
    }

    var available: GameBuild? {
        guard let offer, offer.version > (installed.current?.version ?? 0) else { return nil }
        return offer
    }

    private func perform(_ message: String, _ action: @escaping @MainActor () async throws -> Void) {
        guard !busy else { return }
        failure = nil
        busy = true
        status = message
        Task {
            defer { busy = false; progress = nil }
            do { try await action() }
            catch {
                failure = error.localizedDescription
                status = installed.current == nil ? "Installation unavailable" : "Installed build retained"
            }
        }
    }

    func check(automatic: Bool) {
        perform("Checking for updates") { [self] in
            offer = nil
            installed = try core.local()
            let release = try await core.check()
            offer = release
            if available == nil {
                status = "Up to date"
            } else if installed.current == nil {
                status = "Ready to install"
            } else if automatic && release.version > installed.newest && !core.isRunning {
                try await download(release)
            } else {
                status = "Build " + release.number + " available"
            }
        }
    }

    private func download(_ build: GameBuild) async throws {
        progress = 0
        status = "Installing build " + build.number
        _ = try await core.install(build) { [weak self] value in
            Task { @MainActor in
                guard let self, let old = self.progress else { return }
                self.progress = max(old, value)
                if value >= 0.9 { self.status = "Verifying game" }
            }
        }
        progress = nil
        installed = try core.local()
        status = "Ready to play"
    }

    func install(_ build: GameBuild) {
        perform("Preparing update") { [self] in try await download(build) }
    }

    func restore() {
        perform("Verifying saved build") { [self, core] in
            installed = try await Task.detached { try core.rollback() }.value
            status = "Saved build restored"
        }
    }

    func play() {
        perform("Verifying game") { [self, core] in
            let url = try await Task.detached { try core.playableURL() }.value
            let lock = try PlayerBundle.reserveLaunch()
            defer { close(lock) }
            let configuration = try PlayerBundle.launchConfiguration(isRunning: core.isRunning)
            _ = try await NSWorkspace.shared.openApplication(at: url, configuration: configuration)
            refreshPlayer()
            status = "Ready to play"
        }
    }

    func refreshPlayer() {
        let running = core.isRunning
        guard running != gameOpen else { return }
        gameOpen = running
        failure = nil
        if !gameOpen { quitting = false }
    }

    func quitGame() {
        guard gameOpen, !quitting else { return }
        guard let player = NSRunningApplication.runningApplications(withBundleIdentifier: PlayerBundle.identifier).first
        else { refreshPlayer(); return }
        // Request a normal exit so Unity can finish writing the solo save.
        quitting = player.terminate()
        failure = quitting ? nil : "macOS could not send the quit request to Heliopause."
    }
}

private enum CabinLight {
    static let hull = rgb(0x101C25)
    static let porcelain = rgb(0xF5F3EB)
    static let rain = rgb(0xA9BEC8)
    static let sounding = rgb(0x88DBDC)
    static let cabin = rgb(0xFFC47D)
    static let flare = rgb(0xFF8269)

    private static func rgb(_ value: Int) -> Color {
        Color(.sRGB, red: Double(value >> 16) / 255, green: Double((value >> 8) & 255) / 255,
              blue: Double(value & 255) / 255)
    }
}

private struct LauncherActionStyle: ButtonStyle {
    let primary: Bool

    func makeBody(configuration: Configuration) -> some View {
        Face(primary: primary, configuration: configuration)
    }

    private struct Face: View {
        let primary: Bool
        let configuration: Configuration
        @Environment(\.isEnabled) private var enabled
        @Environment(\.isFocused) private var focused
        @State private var hovering = false

        private var fill: Color {
            if !enabled { return primary ? CabinLight.rain : CabinLight.hull }
            if !primary { return CabinLight.cabin.opacity(hovering || focused || configuration.isPressed ? 0.12 : 0) }
            if configuration.isPressed { return CabinLight.cabin.opacity(0.85) }
            return hovering ? CabinLight.porcelain : CabinLight.cabin
        }

        var body: some View {
            let shape = RoundedRectangle(cornerRadius: 7)
            let secondaryInk = enabled ? CabinLight.porcelain : CabinLight.rain
            configuration.label
                .foregroundStyle(primary ? CabinLight.hull : secondaryInk)
                .background(fill, in: shape)
                .background(CabinLight.hull, in: shape)
                .overlay(shape.strokeBorder(focused ? CabinLight.cabin : .clear).allowsHitTesting(false))
                .onHover { hovering = $0 }
        }
    }
}

struct LauncherView: View {
    @ObservedObject var deck: FlightDeck
    @AppStorage("automatic") private var automatic = true

    private func action(_ text: String, icon: String, primary: Bool, run: @escaping () -> Void) -> some View {
        Button(action: run) {
            HStack(spacing: 10) {
                Image(systemName: icon)
                Text(text).fontWeight(.semibold)
            }
            .frame(minWidth: 136, minHeight: 43)
            .padding(.horizontal, 10)
            .contentShape(Rectangle())
        }.buttonStyle(LauncherActionStyle(primary: primary))
    }

    @State private var reading: Int?
    @State private var confirmQuit = false

    private var notes: some View {
        let saved = deck.installed
        let builds = [deck.offer, saved.current, saved.previous].compactMap { $0 }
        let list = builds.filter { item in
            item.version == saved.current?.version || item.version == saved.previous?.version ||
                item.version == deck.available?.version
        }.reduce(into: [GameBuild]()) { items, item in
            if !items.contains(item) { items.append(item) }
        }.sorted { $0.version > $1.version }
        let focus = list.first { $0.version == reading } ?? saved.current ?? list.first
        return VStack(alignment: .leading, spacing: 12) {
            HStack(spacing: 18) {
                Text("WHAT TO TEST").tracking(2).font(.system(size: 11, weight: .bold)).foregroundStyle(CabinLight.rain)
                ForEach(list, id: \.version) { build in
                    let label = build == saved.current ? "Installed" : build == saved.previous ? "Saved" : "New"
                    let selected = build == focus
                    Button {
                        reading = build.version
                    } label: {
                        Text(build.number + "   " + label)
                            .font(.system(size: 13, weight: .medium)).monospacedDigit()
                            .foregroundStyle(selected ? CabinLight.cabin : CabinLight.rain)
                            .padding(.vertical, 5).padding(.horizontal, 10)
                            .background(selected ? CabinLight.cabin.opacity(0.12) : .clear, in: RoundedRectangle(cornerRadius: 5))
                    }.buttonStyle(.plain)
                }
            }
            ScrollView {
                VStack(alignment: .leading, spacing: 7) {
                    ForEach(Array((focus?.notes ?? []).enumerated()), id: \.offset) { _, line in
                        HStack(alignment: .firstTextBaseline, spacing: 12) {
                            Circle().fill(CabinLight.rain).frame(width: 4, height: 4).offset(y: -3)
                            Text(line).fixedSize(horizontal: false, vertical: true)
                        }
                    }
                    if focus?.notes.isEmpty == true { Text("No test notes shipped with this build.") }
                }.font(.system(size: 13)).frame(maxWidth: .infinity, alignment: .leading)
            }.id(focus?.version)
        }.frame(height: 164, alignment: .topLeading).padding(.vertical, 14)
    }

    var body: some View {
        ZStack(alignment: .topLeading) {
            CabinLight.hull
            if let picture = NSImage(named: "Orbit") {
                Image(nsImage: picture).resizable().scaledToFill()
                    .frame(width: 1030, height: 540).offset(x: 133)
                    .frame(width: 900, height: 640, alignment: .topLeading).clipped()
            }
            LinearGradient(stops: [.init(color: CabinLight.hull, location: 0.16), .init(color: CabinLight.hull.opacity(0.84), location: 0.38),
                                   .init(color: .clear, location: 0.63)], startPoint: .leading, endPoint: .trailing)
            LinearGradient(stops: [.init(color: .clear, location: 0.30), .init(color: CabinLight.hull.opacity(0.93), location: 0.60),
                                   .init(color: CabinLight.hull, location: 0.82)], startPoint: .top, endPoint: .bottom)
            VStack(alignment: .leading, spacing: 0) {
                HStack(spacing: 14) {
                    ZStack {
                        Circle().stroke(lineWidth: 1.6).frame(width: 29, height: 29)
                        Ellipse().stroke(lineWidth: 1.4).frame(width: 44, height: 13).rotationEffect(.degrees(-32))
                    }.frame(width: 40, height: 40)
                    Text("HELIOPAUSE").tracking(6).font(.system(size: 18, weight: .medium))
                }
                Spacer()
                Text(deck.gameOpen ? "GAME RUNNING" : deck.status.uppercased())
                    .tracking(2).font(.system(size: 11, weight: .bold)).foregroundStyle(CabinLight.sounding)
                HStack(alignment: .firstTextBaseline, spacing: 13) {
                    Text("Build").fontWeight(.light)
                    Text(deck.installed.current?.number ?? deck.offer?.number ?? "....").fontWeight(.medium).monospacedDigit()
                }.font(.system(size: 49)).padding(.top, 4)
                Group {
                    if let failure = deck.failure {
                        Text(failure).foregroundStyle(CabinLight.flare)
                            .lineLimit(3).help(failure)
                    } else if deck.gameOpen {
                        Text(deck.quitting ? "Waiting for Heliopause to close. If it stops responding, use Option + Command + Esc." :
                            "Heliopause is open. Closing this launcher leaves the game running.")
                    } else if let progress = deck.progress {
                        ProgressView(value: progress).tint(CabinLight.sounding)
                    } else if let build = deck.available {
                        if build == deck.installed.previous {
                            Text("Build " + build.number + " is saved on this Mac")
                        } else {
                            Text(ByteCountFormatter.string(fromByteCount: build.bytes, countStyle: .file) + " download")
                        }
                    } else if deck.installed.current != nil {
                        Text("Installed on this Mac")
                    }
                }.font(.system(size: 14)).foregroundStyle(CabinLight.rain)
                    .frame(width: 400, height: 54, alignment: .leading)
                HStack(spacing: 12) {
                    if deck.gameOpen {
                        action(deck.quitting ? "Quit requested" : "Quit game", icon: "power", primary: false) {
                            confirmQuit = true
                        }.disabled(deck.quitting)
                    } else if let build = deck.available {
                        if build == deck.installed.previous {
                            action("Restore " + build.number, icon: "arrow.uturn.backward", primary: true) { deck.restore() }
                        } else {
                            action(deck.installed.current == nil ? "Install" : "Update to " + build.number,
                                   icon: "arrow.down.to.line", primary: true) { deck.install(build) }
                        }
                    }
                    if !deck.gameOpen, let current = deck.installed.current {
                        action(deck.available == nil ? "Play" : "Play " + current.number,
                               icon: "play.fill", primary: deck.available == nil) { deck.play() }
                    } else if !deck.gameOpen && deck.offer == nil && !deck.busy {
                        action("Retry", icon: "arrow.clockwise", primary: true) { deck.check(automatic: false) }
                    }
                }.disabled(deck.busy && !deck.gameOpen).frame(height: 48).padding(.top, 7)
                Spacer()
                Divider().overlay(CabinLight.rain.opacity(0.22))
                notes
                Divider().overlay(CabinLight.rain.opacity(0.22))
                HStack(spacing: 24) {
                    Toggle("Auto-update on open", isOn: $automatic).toggleStyle(.switch).controlSize(.small).tint(CabinLight.sounding)
                    Spacer()
                    if !deck.gameOpen, let old = deck.installed.previous, old != deck.available {
                        Button("Restore " + old.number) { deck.restore() }
                    }
                    Button { deck.check(automatic: false) } label: {
                        Label("Check for updates", systemImage: "arrow.clockwise")
                    }
                }.font(.system(size: 13, weight: .medium)).buttonStyle(.plain).disabled(deck.busy).padding(.top, 19)
            }.foregroundStyle(CabinLight.porcelain).padding(.horizontal, 46).padding(.top, 52).padding(.bottom, 25)
        }.frame(width: 900, height: 640, alignment: .topLeading).clipped().preferredColorScheme(.dark)
        .onChange(of: deck.installed.current?.version) { _, version in reading = version }
        .onReceive(NSWorkspace.shared.notificationCenter.publisher(for: NSWorkspace.didLaunchApplicationNotification)) { _ in
            deck.refreshPlayer()
        }
        .onReceive(NSWorkspace.shared.notificationCenter.publisher(for: NSWorkspace.didTerminateApplicationNotification)) { _ in
            deck.refreshPlayer()
            if !deck.gameOpen { confirmQuit = false }
        }
        .alert("Quit Heliopause?", isPresented: $confirmQuit) {
            Button("Cancel", role: .cancel) {}
            Button("Quit game", role: .destructive) { deck.quitGame() }
        } message: {
            Text("This ends the current flight. The launcher stays open.")
        }
    }
}

@main @MainActor
final class Launcher: NSObject, NSApplicationDelegate {
    private var window: NSWindow?
    private var deck: FlightDeck?

    static func main() {
        let application = NSApplication.shared
        let delegate = Launcher()
        application.delegate = delegate
        withExtendedLifetime(delegate) { application.run() }
    }

    func applicationShouldTerminateAfterLastWindowClosed(_ sender: NSApplication) -> Bool { true }

    func applicationDidFinishLaunching(_ notification: Notification) {
        let menu = NSMenu()
        let app = NSMenu()
        app.addItem(withTitle: "Quit Heliopause Launcher", action: #selector(NSApplication.terminate(_:)), keyEquivalent: "q")
        let item = NSMenuItem()
        item.submenu = app
        menu.addItem(item)
        NSApp.mainMenu = menu
        do {
            let model = try FlightDeck()
            deck = model
            let window = NSWindow(contentRect: NSRect(x: 0, y: 0, width: 900, height: 640),
                                 styleMask: [.titled, .closable, .miniaturizable, .fullSizeContentView],
                                 backing: .buffered, defer: false)
            window.title = "Heliopause Launcher"
            window.titleVisibility = .hidden
            window.titlebarAppearsTransparent = true
            window.isReleasedWhenClosed = false
            window.isMovableByWindowBackground = true
            window.appearance = NSAppearance(named: .darkAqua)
            window.contentView = NSHostingView(rootView: LauncherView(deck: model).ignoresSafeArea())
            window.center()
            self.window = window
            window.makeKeyAndOrderFront(nil)
            model.check(automatic: UserDefaults.standard.object(forKey: "automatic") as? Bool ?? true)
        } catch {
            NSAlert(error: error).runModal()
            NSApp.terminate(nil)
        }
    }
}

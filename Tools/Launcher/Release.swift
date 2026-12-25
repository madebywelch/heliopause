import CryptoKit
import Darwin
import Foundation

// Offline tooling only. The launcher target compiles Core.swift without this file.
@main
struct Release {
    static var files: FileManager { .default }

    static func key(at path: URL, create: Bool) throws -> Curve25519.Signing.PrivateKey {
        var directory = path.deletingLastPathComponent().resolvingSymlinksInPath()
        while directory.path != "/" {
            if files.fileExists(atPath: directory.appendingPathComponent(".git").path) {
                throw UpdateFailure("Keep the signing key outside the checkout.")
            }
            directory.deleteLastPathComponent()
        }
        if create && !files.fileExists(atPath: path.path) {
            try files.createDirectory(at: path.deletingLastPathComponent(), withIntermediateDirectories: true,
                                      attributes: [.posixPermissions: 0o700])
            let descriptor = open(path.path, O_WRONLY | O_CREAT | O_EXCL | O_NOFOLLOW, 0o600)
            guard descriptor >= 0 else { throw UpdateFailure("Cannot create the private signing key.") }
            let file = FileHandle(fileDescriptor: descriptor, closeOnDealloc: true)
            try file.write(contentsOf: Curve25519.Signing.PrivateKey().rawRepresentation)
            try file.synchronize()
            try file.close()
        }
        let attrs = try files.attributesOfItem(atPath: path.path)
        guard attrs[.type] as? FileAttributeType == .typeRegular,
              attrs[.posixPermissions] as? Int == 0o600, attrs[.ownerAccountID] as? Int == Int(getuid()) else {
            throw UpdateFailure("The signing key must be a regular file you own with permissions 600.")
        }
        return try Curve25519.Signing.PrivateKey(rawRepresentation: Data(contentsOf: path))
    }

    static func readNotes(_ file: URL) throws -> [String] {
        let text = try String(contentsOf: file, encoding: .utf8)
            .replacingOccurrences(of: "\r\n", with: "\n")
            .trimmingCharacters(in: CharacterSet(charactersIn: "\n"))
        let notes = text.components(separatedBy: "\n").map { $0.trimmingCharacters(in: .whitespaces.subtracting(.controlCharacters)) }
        try GameBuild.validateNotes(notes)
        return notes
    }

    static func assemble(_ app: URL, _ output: URL, key: Curve25519.Signing.PrivateKey, notes: [String]) throws {
        let (version, name, executable) = try PlayerBundle.inspect(app)
        try files.createDirectory(at: output, withIntermediateDirectories: true)
        let archive = output.appendingPathComponent("Heliopause-\(version).zip")
        guard !files.fileExists(atPath: archive.path) else {
            throw UpdateFailure("That build archive already exists. Use a new build number or an empty feed directory.")
        }
        let manifest = output.appendingPathComponent(PlayerBundle.feed)
        if files.fileExists(atPath: manifest.path) {
            let envelope = try JSONDecoder().decode(SignedBuild.self, from: Data(contentsOf: manifest))
            guard try envelope.verified(with: key.publicKey).version < version else {
                throw UpdateFailure("The feed already offers this build or a newer one.")
            }
        }
        let partial = output.appendingPathComponent(".\(UUID().uuidString).zip")
        defer { try? files.removeItem(at: partial) }
        try PlayerBundle.run("/usr/bin/ditto", ["-c", "-k", "--sequesterRsrc", "--keepParent", app.path, partial.path])
        let size = try partial.resourceValues(forKeys: [.fileSizeKey]).fileSize ?? 0
        let build = GameBuild(version: version, name: name, bytes: Int64(size),
                              sha256: try PlayerBundle.digest(partial), executableSHA256: executable, notes: notes)
        let encoder = JSONEncoder()
        encoder.outputFormatting = [.sortedKeys]
        let data = try encoder.encode(build)
        let envelope = SignedBuild(payload: data, signature: try key.signature(for: data))
        _ = try envelope.verified(with: key.publicKey)
        let signed = try encoder.encode(envelope)
        guard signed.count <= PlayerBundle.manifestLimit else {
            throw UpdateFailure("The notes exceed the release manifest size limit.")
        }
        try files.moveItem(at: partial, to: archive)
        try signed.write(to: manifest, options: .atomic)
        print("Signed local build \(version) at \(output.path)")
    }

    static func main() {
        do {
            let args = CommandLine.arguments
            let usage = UpdateFailure("Usage: release keygen KEY | public-key KEY | publish-local KEY Heliopause.app DIRECTORY [NOTES_FILE]")
            guard args.count >= 3 else { throw usage }
            let path = URL(fileURLWithPath: args[2]).standardizedFileURL
            switch (args[1], args.count) {
            case ("keygen", 3), ("public-key", 3):
                print(try key(at: path, create: args[1] == "keygen").publicKey.rawRepresentation.base64EncodedString())
            case ("publish-local", 5), ("publish-local", 6):
                let app = URL(fileURLWithPath: args[3]).resolvingSymlinksInPath()
                let directory = URL(fileURLWithPath: args[4]).resolvingSymlinksInPath()
                let secret = path.resolvingSymlinksInPath().path
                guard !secret.hasPrefix(directory.path+"/"), !secret.hasPrefix(app.path+"/"),
                      !directory.path.hasPrefix(app.path+"/") else {
                    throw UpdateFailure("Use separate directories for the signing key, game and local feed.")
                }
                let notes = try args.count == 6 ? readNotes(URL(fileURLWithPath: args[5])) : []
                try assemble(app, directory, key: key(at: path, create: false), notes: notes)
            default: throw usage
            }
        } catch {
            FileHandle.standardError.write(Data((error.localizedDescription+"\n").utf8))
            exit(1)
        }
    }
}

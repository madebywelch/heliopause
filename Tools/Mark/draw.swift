// Draws every picture of the mark from Mark.svg and Name.svg: mark and name as the game shows them, and the icon of the app.
import AppKit

let root = URL(fileURLWithPath: CommandLine.arguments[1])
let master = try String(contentsOf: root.appendingPathComponent("Tools/Mark/Mark.svg"), encoding: .utf8)
let name = try String(contentsOf: root.appendingPathComponent("Tools/Mark/Name.svg"), encoding: .utf8)
// Two arcs and the sun run together on 16 pixels. The small one goes without the inner arc.
let plain = master.replacingOccurrences(of: "(?m)^.*id=\"inner\".*\n", with: "", options: .regularExpression)
precondition(plain != master, "Mark.svg has no inner arc")

// The game's interface shows the values of a picture as if they were linear light, so its two pictures hold linear values.
func linear(_ svg: String) -> String {
    var out = svg
    for match in svg.matches(of: #/\#([0-9A-F]{6})/#).reversed() {
        let rgb = Int(match.1, radix: 16)!
        let light = [16, 8, 0].map { shift -> Int in
            let v = Double(rgb >> shift & 255) / 255
            return Int(((v <= 0.04045 ? v / 12.92 : pow((v + 0.055) / 1.055, 2.4)) * 255).rounded())
        }
        out.replaceSubrange(match.range, with: String(format: "#%02X%02X%02X", light[0], light[1], light[2]))
    }
    return out
}

let launcher = CommandLine.arguments.count == 3
let output = launcher ? URL(fileURLWithPath: CommandLine.arguments[2]) : root.appendingPathComponent("Assets/Heliopause")

func draw(_ svg: String, _ size: Int, high: Int? = nil, _ path: String, tile margin: CGFloat? = nil, mark part: CGFloat = 1, radius: CGFloat = 0.2) throws {
    let map = NSBitmapImageRep(bitmapDataPlanes: nil, pixelsWide: size, pixelsHigh: high ?? size, bitsPerSample: 8, samplesPerPixel: 4,
                               hasAlpha: true, isPlanar: false, colorSpaceName: .deviceRGB, bytesPerRow: 0, bitsPerPixel: 0)!
    NSGraphicsContext.current = NSGraphicsContext(bitmapImageRep: map)
    let s = CGFloat(size)
    if let margin {
        NSColor(deviceRed: 0x10 / 255, green: 0x1C / 255, blue: 0x25 / 255, alpha: 1).setFill() // Hull in CabinLight.cs
        let tile = NSRect(x: 0, y: 0, width: s, height: s).insetBy(dx: s * margin, dy: s * margin)
        NSBezierPath(roundedRect: tile, xRadius: s * radius, yRadius: s * radius).fill()
    }
    let inset = s * (1 - part) / 2
    NSImage(data: Data(svg.utf8))!.draw(in: NSRect(x: 0, y: 0, width: s, height: CGFloat(high ?? size)).insetBy(dx: inset, dy: inset))
    try map.representation(using: .png, properties: [:])!.write(to: output.appendingPathComponent(path))
}

if launcher {
    try draw(master, 96, "Mark.png")
    try draw(name, 570, high: 48, "Name.png")
    for size in [16, 24, 32, 48, 64, 256] {
        try draw(size == 16 ? plain : master, size, "Icon\(size).png", tile: 0, mark: size == 16 ? 0.875 : 0.8)
    }
    for size in [16, 32, 128, 256, 512] {
        for scale in [1, 2] {
            let pixels = size * scale
            let file = "Heliopause.iconset/icon_\(size)x\(size)\(scale == 1 ? "" : "@2x").png"
            try draw(pixels == 16 ? plain : master, pixels, file, tile: 0.06, mark: 0.62)
        }
    }
    try draw(master, 1024, "Square.png", tile: 0, mark: 0.66, radius: 0)
    try draw(master, 1024, "Round.png", tile: 0, mark: 0.66, radius: 0.5)
    exit(0)
}

try draw(linear(master), 256, "Shore/Resources/Mark.png")
try draw(linear(name), 1520, high: 128, "Shore/Resources/Name.png")
try draw(master, 1024, "Art/Icon.png", tile: 0.06, mark: 0.62)
try draw(master, 48, "Art/Icon48.png", tile: 0, mark: 0.8)
try draw(master, 32, "Art/Icon32.png", tile: 0, mark: 0.8)
try draw(plain, 16, "Art/Icon16.png", tile: 0, mark: 0.875)

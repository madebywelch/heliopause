// AppKit comes with the Studio. Keep the full frames alongside the two sheets.
import AppKit
let folder = URL(fileURLWithPath: CommandLine.arguments[1])
func sheet(_ draw: String, _ land: Int) throws {
    let name = "draw-\(draw)-land-\(land)"
    let csv = try String(contentsOf: folder.appendingPathComponent(name + ".csv"), encoding: .utf8)
    let rows = csv.split(separator: "\n").dropFirst().map { $0.split(separator: ",") }.filter { $0[4] == "300" }
    precondition(rows.count == 12)
    let bitmap = NSBitmapImageRep(bitmapDataPlanes: nil, pixelsWide: 1968, pixelsHigh: 2032,
        bitsPerSample: 8, samplesPerPixel: 4, hasAlpha: true, isPlanar: false,
        colorSpaceName: .deviceRGB, bytesPerRow: 0, bitsPerPixel: 0)!
    NSGraphicsContext.saveGraphicsState()
    NSGraphicsContext.current = NSGraphicsContext(bitmapImageRep: bitmap)!
    NSGraphicsContext.current!.imageInterpolation = .high
    NSColor(white: 0.075, alpha: 1).setFill()
    NSRect(x: 0, y: 0, width: 1968, height: 2032).fill()
    func label(_ text: String, _ x: CGFloat, _ y: CGFloat, _ size: CGFloat, _ bright: Bool) {
        (text as NSString).draw(at: NSPoint(x: x, y: y), withAttributes: [
            .font: NSFont.systemFont(ofSize: size, weight: bright ? .semibold : .regular),
            .foregroundColor: NSColor(white: bright ? 0.97 : 0.76, alpha: 1)])
    }
    label("Vesper    /    Continent 1    /    Land \(land)    /    Draw \(draw)", 20, 1968, 35, true)
    label("Clear morning    •    Low    •    1.76 m    •    Latitude, longitude", 1210, 1974, 24, false)
    for (i, row) in rows.enumerated() {
        let x = CGFloat(16 + (i % 3) * 650), y = CGFloat(1508 - (i / 3) * 493)
        let frame = NSImage(contentsOf: folder.appendingPathComponent(String(row[0]) + ".png"))!
        frame.draw(in: NSRect(x: x, y: y + 68, width: 636, height: 357.75))
        label(String(format: "%02d   ", i + 1) + String(row[1]), x, y + 23, 27, true)
        let degrees = 180 / (2_000_000 * Double.pi)
        label(String(format: "%+.5f°    %+.5f°", Double(row[2])! * degrees, Double(row[3])! * degrees),
              x + 272, y + 24, 24, false)
    }
    NSGraphicsContext.restoreGraphicsState()
    try bitmap.representation(using: .jpeg, properties: [.compressionFactor: 0.94])!.write(to: folder.appendingPathComponent(name + ".jpg"))
}
for draw in CommandLine.arguments.dropFirst(2) {
    for land in [2, ProcessInfo.processInfo.environment["VESPER_PREVIEW"] == "1" ? 4 : 3] { try sheet(draw, land) }
}

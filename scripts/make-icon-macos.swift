// Gera um PNG 1024x1024 com um ícone original (sem marcas): pedaleira estilizada.
// Uso: swift make-icon-macos.swift saida.png
import AppKit
let size = 1024
let rep = NSBitmapImageRep(bitmapDataPlanes: nil, pixelsWide: size, pixelsHigh: size, bitsPerSample: 8,
    samplesPerPixel: 4, hasAlpha: true, isPlanar: false, colorSpaceName: .deviceRGB, bytesPerRow: 0, bitsPerPixel: 0)!
NSGraphicsContext.saveGraphicsState()
NSGraphicsContext.current = NSGraphicsContext(bitmapImageRep: rep)
let s = CGFloat(size)
let body = NSBezierPath(roundedRect: NSRect(x: 60, y: 60, width: s-120, height: s-120), xRadius: 200, yRadius: 200)
NSGradient(starting: NSColor(calibratedRed: 0.16, green: 0.18, blue: 0.24, alpha: 1),
           ending: NSColor(calibratedRed: 0.05, green: 0.06, blue: 0.09, alpha: 1))!.draw(in: body, angle: -90)
// Visor
NSColor(calibratedRed: 0.10, green: 0.75, blue: 0.65, alpha: 1).setFill()
NSBezierPath(roundedRect: NSRect(x: 190, y: 640, width: s-380, height: 190), xRadius: 40, yRadius: 40).fill()
// Linha de onda no visor
let wave = NSBezierPath(); wave.lineWidth = 14; NSColor(calibratedWhite: 0.05, alpha: 1).setStroke()
wave.move(to: NSPoint(x: 230, y: 735))
for i in 0...60 { let x = 230 + CGFloat(i) * (s-460)/60; wave.line(to: NSPoint(x: x, y: 735 + 55*sin(CGFloat(i)*0.55))) }
wave.stroke()
// Quatro botões de pedal
for i in 0..<4 {
    let cx = 190 + CGFloat(i) * ((s-380-170)/3)
    let r = NSBezierPath(roundedRect: NSRect(x: cx, y: 210, width: 170, height: 300), xRadius: 40, yRadius: 40)
    NSGradient(starting: NSColor(calibratedWhite: 0.85, alpha: 1), ending: NSColor(calibratedWhite: 0.55, alpha: 1))!.draw(in: r, angle: -90)
    (i == 1 ? NSColor.systemOrange : NSColor(calibratedWhite: 0.3, alpha: 1)).setFill()
    NSBezierPath(ovalIn: NSRect(x: cx + 60, y: 530, width: 50, height: 50)).fill()
}
NSGraphicsContext.restoreGraphicsState()
try! rep.representation(using: .png, properties: [:])!.write(to: URL(fileURLWithPath: CommandLine.arguments[1]))

import AppKit
import SwiftUI

/// An sRGB color compared by its 8-bit channels, as the Windows `Color` is.
struct CalloutRGB: Equatable, Hashable {
    var red: UInt8
    var green: UInt8
    var blue: UInt8
    var alpha: UInt8 = 255

    init(_ rgb: UInt32) {
        red = UInt8((rgb >> 16) & 0xFF)
        green = UInt8((rgb >> 8) & 0xFF)
        blue = UInt8(rgb & 0xFF)
    }

    init(red: UInt8, green: UInt8, blue: UInt8, alpha: UInt8 = 255) {
        self.red = red
        self.green = green
        self.blue = blue
        self.alpha = alpha
    }

    init?(_ color: Color) {
        guard let c = NSColor(color).usingColorSpace(.sRGB) else { return nil }
        func byte(_ v: CGFloat) -> UInt8 { UInt8(max(0, min(255, (v * 255).rounded()))) }
        self.init(red: byte(c.redComponent), green: byte(c.greenComponent), blue: byte(c.blueComponent),
                  alpha: byte(c.alphaComponent))
    }

    var color: Color {
        Color(nsColor: NSColor(srgbRed: CGFloat(red) / 255, green: CGFloat(green) / 255, blue: CGFloat(blue) / 255,
                               alpha: CGFloat(alpha) / 255))
    }

    var opaque: CalloutRGB {
        var result = self
        result.alpha = 255
        return result
    }

    var luminance: CGFloat {
        func linear(_ channel: UInt8) -> CGFloat {
            let v = CGFloat(channel) / 255
            return v <= 0.04045 ? v / 12.92 : pow((v + 0.055) / 1.055, 2.4)
        }
        return 0.2126 * linear(red) + 0.7152 * linear(green) + 0.0722 * linear(blue)
    }

    static let white = CalloutRGB(0xFFFFFF)
    static let ink = CalloutRGB(0x202124)
    static let clear = CalloutRGB(red: 0, green: 0, blue: 0, alpha: 0)
}

/// Three colors chosen together: text, fill and outline.
struct CalloutPalette: Equatable, Identifiable {
    var id: String
    var name: String
    var text: CalloutRGB
    var fill: CalloutRGB
    var outline: CalloutRGB
}

struct CalloutPaletteGroup: Identifiable {
    var id: String
    var name: String
    var palettes: [CalloutPalette]
}

/// How a text box or callout is drawn apart from its colors: outline weight and, for rectangle
/// and oval callouts, the pointer. `plain` is text without a box.
struct CalloutLook: Equatable, Identifiable {
    var id: String
    var name: String
    var borderWidth: CGFloat
    var pointer: CalloutPointerStyle
    var plain = false
}

/// The look and palette pickers, shared with Windows by id. A look and a palette are independent:
/// changing one keeps the other, so several callouts can share a look in different colors. Both
/// resolve to an ordinary `TextBoxStyle`, text color and pointer style, so nothing new is stored.
/// The ids are part of the `editor.annotate` contract.
enum CalloutStyles {
    static let defaultLook = "crisp"
    static let defaultPalette = "basic.current"
    /// How many looks the picker shows before "More looks".
    static let primaryLookCount = 4

    private static let calloutLooks: [CalloutLook] = [
        CalloutLook(id: "crisp", name: "Crisp", borderWidth: 1, pointer: .arrow),
        CalloutLook(id: "bold", name: "Bold outline", borderWidth: 3, pointer: .arrow),
        CalloutLook(id: "line", name: "Line", borderWidth: 1, pointer: .line),
        CalloutLook(id: "wedge", name: "Wedge", borderWidth: 1, pointer: .wedge),
        CalloutLook(id: "tapered", name: "Tapered", borderWidth: 1, pointer: .tapered),
        CalloutLook(id: "dashed", name: "Dashed", borderWidth: 1, pointer: .dashed),
        CalloutLook(id: "dotted", name: "Dotted", borderWidth: 1, pointer: .dotted),
        CalloutLook(id: "flat", name: "No outline", borderWidth: 0, pointer: .arrow),
        CalloutLook(id: "flat-wedge", name: "Classic wedge", borderWidth: 0, pointer: .wedge),
        CalloutLook(id: "bold-wedge", name: "Bold wedge", borderWidth: 3, pointer: .wedge),
    ]

    private static let thoughtLooks: [CalloutLook] = [
        CalloutLook(id: "crisp", name: "Thin outline", borderWidth: 1, pointer: .wedge),
        CalloutLook(id: "bold", name: "Bold outline", borderWidth: 3, pointer: .wedge),
        CalloutLook(id: "flat", name: "No outline", borderWidth: 0, pointer: .wedge),
    ]

    private static let textLooks: [CalloutLook] = [
        CalloutLook(id: "plain", name: "Plain", borderWidth: 0, pointer: .wedge, plain: true),
        CalloutLook(id: "box", name: "Box", borderWidth: 1, pointer: .wedge),
        CalloutLook(id: "bold", name: "Bold outline", borderWidth: 3, pointer: .wedge),
    ]

    /// The looks for a callout shape, or for plain text when `shape` is nil.
    static func looks(_ shape: CalloutShape?) -> [CalloutLook] {
        switch shape {
        case nil: textLooks
        case .thought: thoughtLooks
        default: calloutLooks
        }
    }

    /// The look with this id for the shape, or the closest one: a look from another shape keeps
    /// its outline weight.
    static func look(_ shape: CalloutShape?, id: String?) -> CalloutLook {
        let candidates = looks(shape)
        if let exact = candidates.first(where: { $0.id == id }) { return exact }
        if shape == nil, id == "plain" { return textLooks[0] }
        let width = (calloutLooks + thoughtLooks + textLooks).first { $0.id == id }?.borderWidth ?? 1
        return candidates.first { !$0.plain && $0.borderWidth == width } ?? candidates.first { !$0.plain }!
    }

    private static func p(_ id: String, _ name: String, _ text: UInt32, _ fill: UInt32, _ outline: UInt32) -> CalloutPalette {
        CalloutPalette(id: id, name: name, text: CalloutRGB(text), fill: CalloutRGB(fill), outline: CalloutRGB(outline))
    }

    private static let wh: UInt32 = 0xFFFFFF, bk: UInt32 = 0x202124

    // Basic: a color with black or white text and a thin dark outline. Soft: the light, mid and
    // dark steps of one hue (Tailwind 100 / 500 / 900), as alert boxes use them. Color-blind safe:
    // the Okabe-Ito set.
    private static let fixedGroups: [CalloutPaletteGroup] = [
        CalloutPaletteGroup(id: "soft", name: "Soft", palettes: [
            p("soft.red", "Red", 0x7F1D1D, 0xFEE2E2, 0xEF4444), p("soft.orange", "Orange", 0x7C2D12, 0xFFEDD5, 0xF97316),
            p("soft.amber", "Amber", 0x78350F, 0xFEF3C7, 0xF59E0B), p("soft.green", "Green", 0x14532D, 0xDCFCE7, 0x22C55E),
            p("soft.teal", "Teal", 0x134E4A, 0xCCFBF1, 0x14B8A6), p("soft.blue", "Blue", 0x1E3A8A, 0xDBEAFE, 0x3B82F6),
            p("soft.violet", "Violet", 0x4C1D95, 0xEDE9FE, 0x8B5CF6), p("soft.pink", "Pink", 0x831843, 0xFCE7F3, 0xEC4899),
            p("soft.slate", "Slate", 0x0F172A, 0xF1F5F9, 0x64748B),
        ]),
        CalloutPaletteGroup(id: "status", name: "Status", palettes: [
            p("status.info", "Info", wh, 0x2563EB, 0x1E40AF), p("status.success", "Success", wh, 0x16A34A, 0x166534),
            p("status.warning", "Warning", bk, 0xFBBF24, 0x92400E), p("status.error", "Error", wh, 0xDC2626, 0x991B1B),
            p("status.info-soft", "Info, soft", 0x1E3A8A, 0xDBEAFE, 0x3B82F6),
            p("status.success-soft", "Success, soft", 0x14532D, 0xDCFCE7, 0x22C55E),
            p("status.warning-soft", "Warning, soft", 0x78350F, 0xFEF3C7, 0xF59E0B),
            p("status.error-soft", "Error, soft", 0x7F1D1D, 0xFEE2E2, 0xEF4444),
        ]),
        CalloutPaletteGroup(id: "nature", name: "Nature", palettes: [
            p("nature.forest", "Forest", 0xF0FDF4, 0x2D6A4F, 0x1B4332), p("nature.moss", "Moss", 0x1B2E14, 0xA7C957, 0x386641),
            p("nature.sand", "Sand", 0x5C4A1F, 0xF2E8CF, 0xBC9A4E), p("nature.clay", "Clay", wh, 0xBC4B31, 0x7A2E1C),
            p("nature.sky", "Sky", 0x0B3954, 0xBFE3F5, 0x4EA8DE), p("nature.ocean", "Ocean", wh, 0x0A4D68, 0x05BFDB),
            p("nature.stone", "Stone", 0x292524, 0xE7E5E4, 0x78716C),
        ]),
        CalloutPaletteGroup(id: "cool", name: "Cool", palettes: [
            p("cool.navy", "Navy", wh, 0x1E3A8A, 0x93C5FD), p("cool.ice", "Ice", 0x0C4A6E, 0xE0F2FE, 0x38BDF8),
            p("cool.teal", "Teal", wh, 0x0F766E, 0x042F2E), p("cool.mint", "Mint", 0x064E3B, 0xD1FAE5, 0x34D399),
            p("cool.periwinkle", "Periwinkle", 0x1E1B4B, 0xC7D2FE, 0x6366F1), p("cool.slate", "Slate", wh, 0x334155, 0x94A3B8),
            p("cool.nord", "Nord", 0xECEFF4, 0x2E3440, 0x88C0D0),
        ]),
        CalloutPaletteGroup(id: "warm", name: "Warm", palettes: [
            p("warm.coral", "Coral", wh, 0xF25F5C, 0x9B2226), p("warm.peach", "Peach", 0x7C2D12, 0xFFD8BE, 0xFB923C),
            p("warm.rose", "Rose", 0x881337, 0xFFE4E6, 0xFB7185), p("warm.plum", "Plum", wh, 0x6D2E46, 0xD5A6BD),
            p("warm.mustard", "Mustard", 0x3D2C00, 0xE9B44C, 0x9C6B00), p("warm.brick", "Brick", wh, 0x9B2915, 0xE9B872),
        ]),
        CalloutPaletteGroup(id: "colorblind", name: "Color-blind safe", palettes: [
            p("colorblind.orange", "Orange", bk, 0xE69F00, bk), p("colorblind.sky", "Sky", bk, 0x56B4E9, bk),
            p("colorblind.green", "Green", wh, 0x009E73, bk), p("colorblind.yellow", "Yellow", bk, 0xF0E442, bk),
            p("colorblind.blue", "Blue", wh, 0x0072B2, bk), p("colorblind.vermilion", "Vermilion", wh, 0xD55E00, bk),
            p("colorblind.purple", "Purple", bk, 0xCC79A7, bk),
        ]),
    ]

    /// The palette groups, Basic first. Basic starts with the annotation color `key`: filled, and
    /// light with a colored outline. `fontPixels` is the text size in image pixels.
    static func groups(key: Color, fontPixels: CGFloat = 28) -> [CalloutPaletteGroup] {
        let keyRGB = (CalloutRGB(key) ?? CalloutRGB(0xE5342E)).opaque
        let contrast = CalloutRGB(TextBoxStyle.contrastText(on: keyRGB.color, fontPixels: fontPixels)) ?? .white
        let basic = CalloutPaletteGroup(id: "basic", name: "Basic", palettes: [
            CalloutPalette(id: "basic.current", name: "Current color", text: contrast, fill: keyRGB, outline: .ink),
            CalloutPalette(id: "basic.current-light", name: "Current color, light", text: .ink, fill: .white, outline: keyRGB),
            CalloutPalette(id: "basic.black", name: "Black", text: .white, fill: .ink, outline: .white),
            CalloutPalette(id: "basic.white", name: "White", text: .ink, fill: .white, outline: CalloutRGB(0x8A8F98)),
            p("basic.red", "Red", wh, 0xDC2626, bk), p("basic.blue", "Blue", wh, 0x2563EB, bk),
            p("basic.green", "Green", wh, 0x16A34A, bk), p("basic.yellow", "Yellow", bk, 0xFACC15, bk),
            p("basic.orange", "Orange", bk, 0xF97316, bk), p("basic.purple", "Purple", wh, 0x7C3AED, bk),
            p("basic.pink", "Pink", wh, 0xDB2777, bk), p("basic.gray", "Gray", wh, 0x64748B, bk),
        ])
        return [basic] + fixedGroups
    }

    static func palettes(key: Color, fontPixels: CGFloat = 28) -> [CalloutPalette] {
        groups(key: key, fontPixels: fontPixels).flatMap(\.palettes)
    }

    static func palette(_ id: String?, key: Color, fontPixels: CGFloat = 28) -> CalloutPalette? {
        palettes(key: key, fontPixels: fontPixels).first { $0.id == id }
    }

    /// Plain text takes the palette's fill as its color, or its text color when the fill is too
    /// light to read on most screenshots.
    static func plainTextColor(_ palette: CalloutPalette) -> CalloutRGB {
        palette.fill.luminance > 0.6 ? palette.text : palette.fill
    }

    /// The style, text color and pointer for `look` in `palette`. The pointer only changes on
    /// rectangle and oval callouts. `fontSize` is in editor reference units.
    static func apply(shape: CalloutShape?, look: CalloutLook, palette: CalloutPalette, key: Color, fontSize: CGFloat,
                      imageWidth: CGFloat = 800, pointer: CalloutPointerStyle)
        -> (style: TextBoxStyle, text: Color, pointer: CalloutPointerStyle) {
        let nextPointer = shape == .rectangle || shape == .oval ? look.pointer : pointer
        if look.plain, shape == nil {
            return (.plain, plainTextColor(palette).color, nextPointer)
        }
        let metrics = TextBoxStyle.resolved(.solid, currentTextColor: .white, key: key, fontSize: fontSize,
                                            imageWidth: imageWidth).style
        var style = TextBoxStyle(preset: .custom, backgroundColor: palette.fill.color, borderColor: palette.outline.color,
                                 borderWidth: look.borderWidth, padding: metrics.padding, cornerRadius: metrics.cornerRadius)
        // Keep the familiar preset name when the result is one of the original styles.
        for preset in [TextBoxPreset.solid, .outline, .dark, .light] {
            let legacy = TextBoxStyle.resolved(preset, currentTextColor: .white, key: key, fontSize: fontSize,
                                               imageWidth: imageWidth)
            if CalloutRGB(legacy.textColor) == palette.text, sameBox(legacy.style, style) {
                style.preset = preset
                break
            }
        }
        return (style, palette.text.color, nextPointer)
    }

    /// The current colors as a palette, so a new look keeps them.
    static func currentColors(style: TextBoxStyle, text: Color, key: Color, fontPixels: CGFloat = 28) -> CalloutPalette {
        let fill = CalloutRGB(style.backgroundColor) ?? .clear
        let textRGB = CalloutRGB(text) ?? .ink
        if fill.alpha == 0, style.borderWidth == 0 {
            // Plain text has no fill to keep: give the box the palette whose plain color it is.
            return palettes(key: key, fontPixels: fontPixels).first { plainTextColor($0) == textRGB }
                ?? palette(defaultPalette, key: key, fontPixels: fontPixels)!
        }
        return CalloutPalette(id: "custom", name: "Custom", text: textRGB, fill: fill,
                              outline: CalloutRGB(style.borderColor) ?? .clear)
    }

    static func matchLook(shape: CalloutShape?, style: TextBoxStyle, pointer: CalloutPointerStyle) -> String? {
        let fill = CalloutRGB(style.backgroundColor) ?? .clear
        for look in looks(shape) {
            if look.plain {
                if fill.alpha == 0, style.borderWidth == 0 { return look.id }
                continue
            }
            if abs(style.borderWidth - look.borderWidth) > 0.001 { continue }
            if shape == .rectangle || shape == .oval, pointer.normalized() != look.pointer { continue }
            if shape == nil, fill.alpha == 0 { continue }
            return look.id
        }
        return nil
    }

    /// The palette these colors come from. Several palettes can share colors (Status "Success,
    /// soft" is Soft "Green"), so `prefer`, a palette or group id, is tried first: the picker
    /// keeps showing the one that was picked.
    static func matchPalette(shape: CalloutShape?, style: TextBoxStyle, text: Color, key: Color, fontPixels: CGFloat = 28,
                             prefer: String? = nil) -> String? {
        let fill = CalloutRGB(style.backgroundColor) ?? .clear
        let border = CalloutRGB(style.borderColor) ?? .clear
        let textRGB = CalloutRGB(text) ?? .ink
        let plain = shape == nil && fill.alpha == 0 && style.borderWidth == 0
        let group = prefer.map { String($0.split(separator: ".", maxSplits: 1, omittingEmptySubsequences: false)[0]) + "." }
        func rank(_ palette: CalloutPalette) -> Int {
            palette.id == prefer ? 0 : group.map { palette.id.hasPrefix($0) } == true ? 1 : 2
        }
        let ordered = palettes(key: key, fontPixels: fontPixels).enumerated()
            .sorted { (rank($0.element), $0.offset) < (rank($1.element), $1.offset) }
            .map(\.element)
        for palette in ordered {
            let matches = plain
                ? plainTextColor(palette) == textRGB
                : palette.fill == fill && palette.text == textRGB && (style.borderWidth <= 0 || palette.outline == border)
            if matches { return palette.id }
        }
        return nil
    }

    private static func sameBox(_ a: TextBoxStyle, _ b: TextBoxStyle) -> Bool {
        CalloutRGB(a.backgroundColor) == CalloutRGB(b.backgroundColor) && CalloutRGB(a.borderColor) == CalloutRGB(b.borderColor)
            && abs(a.borderWidth - b.borderWidth) < 0.001 && abs(a.padding - b.padding) < 0.001
            && abs(a.cornerRadius - b.cornerRadius) < 0.001
    }
}

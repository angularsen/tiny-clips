import AppKit
import CoreGraphics
import SwiftUI
import Foundation

// Callout pointers with several arrows and connector styles. A port of the Windows
// `CalloutGeometry`, `CalloutConnectorGeometry` and `CalloutPointerStyle`; both platforms load
// `shared/screenshot/fixtures/callout`. Coordinates are y-down source-image pixels in the body's
// unrotated frame, like the rest of `CalloutGeometry`.

/// How a callout reaches what it points at: the classic wedge that is part of the bubble, or a
/// connector line drawn from the bubble's edge to the tip.
enum CalloutPointerKind: String, Codable, Equatable {
    case wedge, connector
}

enum CalloutLineDash: String, CaseIterable, Codable, Equatable {
    case solid, dashed, dotted

    var label: String {
        switch self {
        case .solid: "Solid"
        case .dashed: "Dashed"
        case .dotted: "Dotted"
        }
    }
}

/// What a connector ends in, at the tip or at the bubble.
enum CalloutLineEnd: String, CaseIterable, Codable, Equatable {
    case none, arrow, dot

    var label: String {
        switch self {
        case .none: "None"
        case .arrow: "Arrow"
        case .dot: "Dot"
        }
    }
}

/// Pointer style presets, in the order the inspector lists them.
enum CalloutPointerPreset: String, CaseIterable, Equatable {
    case wedge, arrow, tapered, line, dashed, dotted, custom

    static let choices: [CalloutPointerPreset] = [.wedge, .arrow, .tapered, .line, .dashed, .dotted]

    var label: String {
        switch self {
        case .wedge: "Wedge"
        case .arrow: "Arrow"
        case .tapered: "Tapered arrow"
        case .line: "Line"
        case .dashed: "Dashed"
        case .dotted: "Dotted"
        case .custom: "Custom"
        }
    }
}

/// A callout's pointer style, shared by all of its arrows. `width` is the connector's line width
/// in source-image pixels, or 0 to follow the font size. `taper` thins the line toward the bubble
/// (0 = even, 1 = a point). `bend` curves it as the arrow tool's bend does. `merged` (the presets'
/// default) makes the connector part of the bubble, filled and outlined with it; otherwise it is
/// drawn in the bubble's outline color.
struct CalloutPointerStyle: Codable, Equatable {
    var kind: CalloutPointerKind
    var dash: CalloutLineDash
    var start: CalloutLineEnd
    var end: CalloutLineEnd
    var width: CGFloat
    var taper: CGFloat
    var bend: CGFloat
    var headScale: CGFloat
    var merged: Bool

    static let maximumWidth: CGFloat = 40
    static let maximumBend: CGFloat = 0.6
    static let headScaleRange: ClosedRange<CGFloat> = 0.5...3

    static let wedge = CalloutPointerStyle(kind: .wedge, dash: .solid, start: .none, end: .none,
                                           width: 0, taper: 0, bend: 0, headScale: 1, merged: false)
    static let arrow = connector(.solid, .arrow, headScale: 0.7)
    static let tapered = connector(.solid, .arrow, taper: 0.6, headScale: 0.8)
    static let line = connector(.solid, .dot, headScale: 0.8)
    static let dashed = connector(.dashed, .arrow)
    static let dotted = connector(.dotted, .dot)

    private static func connector(_ dash: CalloutLineDash, _ end: CalloutLineEnd,
                                  taper: CGFloat = 0, headScale: CGFloat = 1) -> CalloutPointerStyle {
        CalloutPointerStyle(kind: .connector, dash: dash, start: .none, end: end,
                            width: 0, taper: taper, bend: 0, headScale: headScale, merged: true)
    }

    static func preset(_ preset: CalloutPointerPreset) -> CalloutPointerStyle {
        switch preset {
        case .arrow: arrow
        case .tapered: tapered
        case .line: line
        case .dashed: dashed
        case .dotted: dotted
        case .wedge, .custom: wedge
        }
    }

    /// The preset this style matches, or `.custom`.
    var preset: CalloutPointerPreset {
        if kind == .wedge { return .wedge }
        for preset in CalloutPointerPreset.choices where preset != .wedge && matches(.preset(preset)) {
            return preset
        }
        return .custom
    }

    var isConnector: Bool { kind == .connector }

    /// The connector width before any explicit `width`: a little heavier than a text stroke, and
    /// up to three times that when the line is part of the bubble. `fontPixels` is in image pixels.
    func autoWidth(fontPixels: CGFloat) -> CGFloat {
        min(24, max(2, (0.14 * fontPixels).rounded(.toNearestOrAwayFromZero))) * autoWeight
    }

    /// How many text strokes wide an automatic connector is. A solid line with an arrowhead is the
    /// heaviest; without one, or broken into dashes or dots, the same width reads heavier, so those
    /// are drawn thinner.
    private var autoWeight: CGFloat {
        guard merged else { return 1 }
        switch dash {
        case .dashed: return 2
        case .dotted: return 2.5
        case .solid: return start == .arrow || end == .arrow ? 3 : 2
        }
    }

    func resolvedWidth(fontPixels: CGFloat) -> CGFloat {
        width > 0 ? width : autoWidth(fontPixels: fontPixels)
    }

    /// Clamps every field into its supported range.
    func normalized() -> CalloutPointerStyle {
        var result = self
        result.width = width.isFinite ? min(max(width, 0), Self.maximumWidth) : 0
        result.taper = taper.isFinite ? min(max(taper, 0), 1) : 0
        result.bend = bend.isFinite ? min(max(bend, -Self.maximumBend), Self.maximumBend) : 0
        result.headScale = headScale.isFinite
            ? min(max(headScale, Self.headScaleRange.lowerBound), Self.headScaleRange.upperBound) : 1
        return result
    }

    private func matches(_ other: CalloutPointerStyle) -> Bool {
        kind == other.kind && dash == other.dash && start == other.start && end == other.end && merged == other.merged
            && abs(width - other.width) < 0.001 && abs(taper - other.taper) < 0.001
            && abs(bend - other.bend) < 0.001 && abs(headScale - other.headScale) < 0.001
    }
}

/// An elliptical arc, clockwise on screen (increasing angle in y-down coordinates).
struct CalloutArc: Equatable {
    var center: CGPoint
    var radiusX: CGFloat
    var radiusY: CGFloat
    var start: CGFloat
    var sweep: CGFloat

    func at(_ fraction: CGFloat) -> CGPoint {
        CGPoint(x: center.x + radiusX * cos(start + sweep * fraction),
                y: center.y + radiusY * sin(start + sweep * fraction))
    }
}

/// A line, quadratic curve, or clockwise elliptical arc (at most half a turn).
struct CalloutPathSegment: Equatable {
    var end: CGPoint
    var control: CGPoint? = nil
    var arc: CalloutArc? = nil
}

/// One closed contour.
struct CalloutPath: Equatable {
    var start: CGPoint
    var segments: [CalloutPathSegment]

    func add(to path: CGMutablePath, transform: CGAffineTransform = .identity) {
        path.move(to: start, transform: transform)
        for segment in segments {
            if let arc = segment.arc {
                let unit = CGAffineTransform(translationX: arc.center.x, y: arc.center.y)
                    .scaledBy(x: arc.radiusX, y: arc.radiusY)
                    .concatenating(transform)
                path.addArc(center: .zero, radius: 1, startAngle: arc.start, endAngle: arc.start + arc.sweep,
                            clockwise: false, transform: unit)
            } else if let control = segment.control {
                path.addQuadCurve(to: segment.end, control: control, transform: transform)
            } else {
                path.addLine(to: segment.end, transform: transform)
            }
        }
        path.closeSubpath()
    }

    /// The contour as a polygon, for picking and tests.
    func flattened() -> [CGPoint] {
        var polygon = [start]
        for segment in segments {
            let from = polygon[polygon.count - 1]
            if let arc = segment.arc {
                let n = min(512, max(2, Int((arc.sweep * sqrt(max(arc.radiusX, arc.radiusY))).rounded(.up))))
                for i in 1..<n { polygon.append(arc.at(CGFloat(i) / CGFloat(n))) }
            } else if let control = segment.control {
                let deviation = hypot(from.x - 2 * control.x + segment.end.x, from.y - 2 * control.y + segment.end.y)
                let n = min(512, max(1, Int(sqrt(deviation).rounded(.up))))
                for i in 1..<max(n, 1) where n > 1 {
                    polygon.append(ArrowGeometry.pointOnCurve(from, control, segment.end, CGFloat(i) / CGFloat(n)))
                }
            }
            polygon.append(segment.end)
        }
        return polygon
    }
}

/// Everything a renderer draws for a callout. `body` is filled with the bubble's fill and
/// outlined with its border; when `mergeBody` is set its contours overlap and are merged into one
/// outline first. `ink` holds connector polygons, all wound the same way, filled (nonzero) with
/// the ink color after the body.
struct CalloutDrawing {
    var body: [CalloutPath]
    var mergeBody: Bool
    var ink: [[CGPoint]]

    /// The body as one path, merged into its true outline when its contours overlap.
    func bodyPath(transform: CGAffineTransform = .identity) -> CGPath {
        let path = CGMutablePath()
        for contour in body { contour.add(to: path, transform: transform) }
        return mergeBody ? path.normalized(using: .winding) : path
    }

    func inkPath(transform: CGAffineTransform = .identity) -> CGPath? {
        guard !ink.isEmpty else { return nil }
        let path = CGMutablePath()
        for polygon in ink where polygon.count > 2 {
            path.addLines(between: polygon, transform: transform)
            path.closeSubpath()
        }
        return path
    }
}

extension CalloutGeometry {
    static let maximumTips = 16
    static let maximumThoughtDots = 12

    private static func ellipseDistance(_ body: CGRect, _ point: CGPoint) -> CGFloat {
        hypot((point.x - body.midX) / (body.width / 2), (point.y - body.midY) / (body.height / 2))
    }

    /// Whether a tip shows a pointer: outside the body, and the wedge has a size.
    static func hasPointer(body: CGRect, tip: CGPoint, cornerRadius: CGFloat, pointerWidth: CGFloat,
                           shape: CalloutShape) -> Bool {
        shape == .rectangle
            ? attachment(body: body, tip: tip, cornerRadius: cornerRadius, pointerWidth: pointerWidth) != nil
            : pointerWidth > 0 && body.width > 0 && body.height > 0 && ellipseDistance(body, tip) > 1
    }

    /// Rebases a local tip when the body center changes while keeping its visual position.
    static func rebaseTip(_ tip: CGPoint, from oldBody: CGRect, to newBody: CGRect, rotation: CGFloat) -> CGPoint {
        let world = RotatableAnnotationGeometry.rotate(tip, around: CGPoint(x: oldBody.midX, y: oldBody.midY), by: rotation)
        return RotatableAnnotationGeometry.rotate(world, around: CGPoint(x: newBody.midX, y: newBody.midY), by: -rotation)
    }

    /// Contours for a callout with any number of pointers. With no tips (or only tips inside the
    /// body) this is the plain body.
    static func contours(body: CGRect, tips: [CGPoint], cornerRadius: CGFloat, pointerWidth: CGFloat,
                         shape: CalloutShape) -> [CalloutPath] {
        guard body.width > 0, body.height > 0 else { return [] }
        if shape == .rectangle { return [buildPath(body: body, tips: tips, cornerRadius: cornerRadius, pointerWidth: pointerWidth)] }
        let c = CGPoint(x: body.midX, y: body.midY)
        let rx = body.width / 2, ry = body.height / 2
        if shape == .oval {
            var wedges: [(angle: CGFloat, delta: CGFloat, tip: CGPoint)] = []
            for tip in tips where hasPointer(body: body, tip: tip, cornerRadius: cornerRadius,
                                             pointerWidth: pointerWidth, shape: shape) {
                let angle = atan2((tip.y - c.y) / ry, (tip.x - c.x) / rx)
                let tangent = hypot(rx * sin(angle), ry * cos(angle))
                var delta = min(.pi / 3, asin(min(1, pointerWidth / (2 * tangent))))
                delta = min(delta, acos(1 / ellipseDistance(body, tip)))
                wedges.append((angle, delta, tip))
            }
            if wedges.isEmpty {
                // Keep the historical start angle for a single hidden tip.
                let tip = tips.first ?? c
                return [ellipsePath(center: c, rx: rx, ry: ry, angle: atan2((tip.y - c.y) / ry, (tip.x - c.x) / rx),
                                    delta: 0, tip: tip)]
            }
            if wedges.count == 1 {
                return [ellipsePath(center: c, rx: rx, ry: ry, angle: wedges[0].angle, delta: wedges[0].delta, tip: wedges[0].tip)]
            }
            return [multiWedgeEllipsePath(center: c, rx: rx, ry: ry, wedges: wedges)]
        }
        var paths = [cloudPath(body: body)]
        for tip in tips {
            for dot in thoughtDots(body: body, tip: tip, width: pointerWidth) {
                paths.append(ellipsePath(center: dot.center, rx: dot.radius, ry: dot.radius, angle: 0, delta: 0, tip: .zero))
            }
        }
        return paths
    }

    private static func cloudPath(body: CGRect) -> CalloutPath {
        let arcs = cloudArcs(body: body)
        guard let first = arcs.first else { return CalloutPath(start: CGPoint(x: body.midX, y: body.midY), segments: []) }
        let start = CGPoint(x: first.center.x + first.radius * cos(first.start), y: first.center.y + first.radius * sin(first.start))
        return CalloutPath(start: start, segments: arcs.map {
            CalloutPathSegment(end: $0.end, arc: CalloutArc(center: $0.center, radiusX: $0.radius, radiusY: $0.radius,
                                                             start: $0.start, sweep: $0.sweep))
        })
    }

    // One closed ellipse with a wedge per pointer, walked clockwise by angle. Neighbouring wedges
    // that would overlap meet halfway between their tips instead, so the contour never folds back.
    private static func multiWedgeEllipsePath(center: CGPoint, rx: CGFloat, ry: CGFloat,
                                              wedges: [(angle: CGFloat, delta: CGFloat, tip: CGPoint)]) -> CalloutPath {
        let turn = 2 * CGFloat.pi
        let sorted = wedges
            .map { (angle: ($0.angle.truncatingRemainder(dividingBy: turn) + turn).truncatingRemainder(dividingBy: turn),
                    delta: $0.delta, tip: $0.tip) }
            .enumerated()
            .sorted { $0.element.angle != $1.element.angle ? $0.element.angle < $1.element.angle : $0.offset < $1.offset }
            .map(\.element)
        let n = sorted.count
        var lo = sorted.map { $0.angle - $0.delta }
        var hi = sorted.map { $0.angle + $0.delta }
        for i in 0..<n {
            let next = (i + 1) % n
            let wrap: CGFloat = next == 0 ? turn : 0
            if hi[i] > lo[next] + wrap {
                let mid = (sorted[i].angle + sorted[next].angle + wrap) / 2
                hi[i] = mid
                lo[next] = mid - wrap
            }
        }
        func at(_ angle: CGFloat) -> CGPoint { CGPoint(x: center.x + rx * cos(angle), y: center.y + ry * sin(angle)) }
        let start = at(hi[0])
        var segments: [CalloutPathSegment] = []
        for i in 0..<n {
            let next = (i + 1) % n
            let from = hi[i]
            let to = lo[next] + (next == 0 ? turn : 0)
            let sweep = to - from
            // Renderers draw each arc as a small arc, so split anything past half a turn.
            let pieces = sweep > .pi ? 2 : 1
            var piece = 0
            while piece < pieces, sweep > 1e-9 {
                let arc = CalloutArc(center: center, radiusX: rx, radiusY: ry,
                                     start: from + sweep * CGFloat(piece) / CGFloat(pieces), sweep: sweep / CGFloat(pieces))
                segments.append(CalloutPathSegment(end: arc.at(1), arc: arc))
                piece += 1
            }
            segments.append(CalloutPathSegment(end: sorted[next].tip))
            segments.append(CalloutPathSegment(end: next == 0 ? start : at(hi[next])))
        }
        return CalloutPath(start: start, segments: segments)
    }

    // Replace the small arc facing the tip with two lines. There is no separate triangle to
    // double-paint translucent fill or leave an outline across the pointer base.
    private static func ellipsePath(center: CGPoint, rx: CGFloat, ry: CGFloat, angle: CGFloat, delta: CGFloat,
                                    tip: CGPoint) -> CalloutPath {
        let first = CalloutArc(center: center, radiusX: rx, radiusY: ry, start: angle + delta, sweep: .pi - delta)
        var second = first
        second.start = angle + .pi
        let start = first.at(0)
        var segments = [
            CalloutPathSegment(end: first.at(1), arc: first),
            CalloutPathSegment(end: delta > 0 ? second.at(1) : start, arc: second),
        ]
        if delta > 0 {
            segments.append(CalloutPathSegment(end: tip))
            segments.append(CalloutPathSegment(end: start))
        }
        return CalloutPath(start: start, segments: segments)
    }

    /// The thought trail: dots shrinking from the cloud to the tip. A short trail has three; a
    /// longer one adds dots so the space between neighbours stays about one dot wide instead of
    /// stretching when the dots reach their maximum size.
    static func thoughtDots(body: CGRect, tip: CGPoint, width: CGFloat) -> [(center: CGPoint, radius: CGFloat)] {
        let distance = ellipseDistance(body, tip)
        guard width > 0, distance > 1 else { return [] }
        let c = CGPoint(x: body.midX, y: body.midY)
        let boundary = CGPoint(x: c.x + (tip.x - c.x) / distance, y: c.y + (tip.y - c.y) / distance)
        let gap = hypot(tip.x - boundary.x, tip.y - boundary.y)
        let radius = min(width / 2, gap * 0.14)
        guard radius > 0 else { return [] }
        func along(_ length: CGFloat) -> CGPoint {
            CGPoint(x: boundary.x + (tip.x - boundary.x) * length / gap, y: boundary.y + (tip.y - boundary.y) * length / gap)
        }
        func dotRadius(_ i: Int, _ n: Int) -> CGFloat { radius * pow(0.4, CGFloat(i) / CGFloat(n - 1)) }
        func pairs(_ n: Int) -> CGFloat {
            (0..<(n - 1)).reduce(0) { $0 + dotRadius($1, n) + dotRadius($1 + 1, n) }
        }

        // The first dot sits as close to the cloud on a long trail as on a short one.
        let start = min(0.22 * gap, 1.6 * radius)
        var count = 3
        while count < maximumThoughtDots {
            // Centre-to-centre spacing over the sum of neighbouring radii. Two leaves a gap of
            // about one dot between neighbours, which is what three dots have on a short trail.
            let end = gap - dotRadius(count - 1, count)
            if (end - start) / pairs(count) <= 2.05 { break }
            count += 1
        }
        let last = gap - dotRadius(count - 1, count)
        let total = pairs(count)
        var at = start
        var dots: [(center: CGPoint, radius: CGFloat)] = []
        for i in 0..<count {
            dots.append((along(at), dotRadius(i, count)))
            if i < count - 1 { at += (last - start) * (dotRadius(i, count) + dotRadius(i + 1, count)) / total }
        }
        return dots
    }

    /// Conservative visual bounds of the rotated callout with any number of pointers, including
    /// its centered outline. `rotation` is in radians.
    static func visualBounds(body: CGRect, tips: [CGPoint], cornerRadius: CGFloat, pointerWidth: CGFloat,
                             rotation: CGFloat, outlineWidth: CGFloat, shape: CalloutShape) -> CGRect {
        let center = CGPoint(x: body.midX, y: body.midY)
        var points: [CGPoint] = []
        if shape != .oval {
            points = [CGPoint(x: body.minX, y: body.minY), CGPoint(x: body.maxX, y: body.minY),
                      CGPoint(x: body.maxX, y: body.maxY), CGPoint(x: body.minX, y: body.maxY)]
                .map { RotatableAnnotationGeometry.rotate($0, around: center, by: rotation) }
        } else {
            // Only the oval is bounded by the rotated inscribed ellipse.
            let dx = hypot(body.width * cos(rotation), body.height * sin(rotation)) / 2
            let dy = hypot(body.width * sin(rotation), body.height * cos(rotation)) / 2
            points = [CGPoint(x: center.x - dx, y: center.y - dy), CGPoint(x: center.x + dx, y: center.y + dy)]
        }
        for tip in tips where hasPointer(body: body, tip: tip, cornerRadius: cornerRadius, pointerWidth: pointerWidth, shape: shape) {
            if shape == .thought {
                for dot in thoughtDots(body: body, tip: tip, width: pointerWidth) {
                    let c = RotatableAnnotationGeometry.rotate(dot.center, around: center, by: rotation)
                    points.append(CGPoint(x: c.x - dot.radius, y: c.y - dot.radius))
                    points.append(CGPoint(x: c.x + dot.radius, y: c.y + dot.radius))
                }
            } else {
                points.append(RotatableAnnotationGeometry.rotate(tip, around: center, by: rotation))
            }
        }
        let half = max(0, outlineWidth) / 2
        let left = points.map(\.x).min()! - half, top = points.map(\.y).min()! - half
        return CGRect(x: left, y: top, width: points.map(\.x).max()! + half - left, height: points.map(\.y).max()! + half - top)
    }

    static func buildPath(body: CGRect, tips: [CGPoint], cornerRadius: CGFloat, pointerWidth: CGFloat) -> CalloutPath {
        let radius = min(max(cornerRadius, 0), min(body.width, body.height) / 2)
        let outline = RoundedOutline(body: body, radius: radius)
        // Each wedge's base is centred on the outline point nearest its tip and follows the
        // outline, so it slides smoothly around a corner instead of jumping to the next edge.
        // Bases that would overlap are spread apart along the outline.
        let c = CGPoint(x: body.midX, y: body.midY)
        let anchors = tips.enumerated()
            .filter { attachment(body: body, tip: $0.element, cornerRadius: radius, pointerWidth: pointerWidth) != nil }
            .map { (at: outline.nearest($0.element), tip: $0.element, order: $0.offset) }
            // Tips nearest the same point (off a sharp corner) keep the order they go round in.
            .sorted {
                if $0.at != $1.at { return $0.at < $1.at }
                let a = atan2($0.tip.y - c.y, $0.tip.x - c.x), b = atan2($1.tip.y - c.y, $1.tip.x - c.x)
                return a != b ? a < b : $0.order < $1.order
            }
        // Narrow the wedges when a small bubble has more than fit side by side with a gap.
        let half = min(min(pointerWidth / 2, outline.length / 8), outline.length / (4 * CGFloat(max(1, anchors.count))))
        let spread = spreadApart(anchors.map(\.at), spacing: 3 * half, length: outline.length)
        let wedges = anchors.enumerated().map { (from: spread[$0.offset] - half, tip: $0.element.tip) }

        // Start on the outline outside every base, so closing the contour never runs across one.
        var start: CGFloat = 0
        for candidate in [0] + wedges.map({ $0.from + 2 * half })
        where wedges.allSatisfy({ !outline.within(candidate, from: $0.from, to: $0.from + 2 * half) }) {
            start = outline.wrap(candidate)
            break
        }

        // Pointers are walked clockwise. Overlapping pointers make the contour cross itself; that
        // still fills correctly with the nonzero rule, and renderers merge it into one outline.
        var segments: [CalloutPathSegment] = []
        var at: CGFloat = 0
        let ordered = wedges.enumerated()
            .map { (from: outline.wrap($0.element.from - start), tip: $0.element.tip, order: $0.offset) }
            .sorted { $0.from != $1.from ? $0.from < $1.from : $0.order < $1.order }
        for wedge in ordered {
            if wedge.from > at {
                outline.walk(from: start + at, to: start + wedge.from, into: &segments)
            } else {
                segments.append(CalloutPathSegment(end: outline.at(start + wedge.from)))
            }
            segments.append(CalloutPathSegment(end: wedge.tip))
            at = wedge.from + 2 * half
            segments.append(CalloutPathSegment(end: outline.at(start + at)))
        }
        outline.walk(from: start + at, to: start + outline.length, into: &segments)
        return CalloutPath(start: outline.at(start), segments: segments)
    }

    // Pushes sorted positions on a loop of this length apart until neighbours are at least
    // `spacing` apart, keeping their order, so wedge bases leave a gap between them like separate
    // arrows do. Every overlap is split evenly between both neighbours in the same pass, so a
    // crowd spreads around its middle instead of drifting round the loop.
    private static func spreadApart(_ positions: [CGFloat], spacing: CGFloat, length: CGFloat) -> [CGFloat] {
        let n = positions.count
        guard n >= 2, length > 0 else { return positions }
        let spacing = min(spacing, length / CGFloat(n) * 0.999)
        var p = positions
        var push = [CGFloat](repeating: 0, count: n)
        for _ in 0..<2000 {
            for i in 0..<n { push[i] = 0 }
            var moved = false
            for i in 0..<n {
                let j = (i + 1) % n
                let overlap = spacing - (p[j] + (j == 0 ? length : 0) - p[i])
                if overlap <= 1e-6 { continue }
                push[i] -= overlap / 2
                push[j] += overlap / 2
                moved = true
            }
            if !moved { break }
            for i in 0..<n { p[i] += push[i] * 0.5 }
        }
        return p
    }

    /// Test each filled contour; the spaces between thought dots are not a tail.
    static func contains(body: CGRect, tips: [CGPoint], cornerRadius: CGFloat, pointerWidth: CGFloat, shape: CalloutShape,
                         point: CGPoint, tolerance: CGFloat) -> Bool {
        let reach = tolerance + (shape == .thought ? pointerWidth / 2 : 0)
        var left = body.minX, top = body.minY, right = body.maxX, bottom = body.maxY
        for tip in tips {
            left = min(left, tip.x); top = min(top, tip.y); right = max(right, tip.x); bottom = max(bottom, tip.y)
        }
        if point.x < left - reach || point.x > right + reach || point.y < top - reach || point.y > bottom + reach { return false }
        return contours(body: body, tips: tips, cornerRadius: cornerRadius, pointerWidth: pointerWidth, shape: shape)
            .contains { ArrowGeometry.outlineContains($0.flattened(), point: point, tolerance: tolerance) }
    }
}

/// The rounded body outline as eight clockwise pieces (four edges, four corner curves) from the
/// start of the top edge, addressed by distance along the outline.
private struct RoundedOutline {
    private static let samples = 32
    private struct Piece {
        var start: CGPoint
        var control: CGPoint?
        var end: CGPoint
        var offset: CGFloat
        var length: CGFloat
        var table: [CGFloat]?
    }

    private var pieces: [Piece] = []
    private(set) var length: CGFloat = 0

    init(body: CGRect, radius r: CGFloat) {
        let left = body.minX, top = body.minY, right = body.maxX, bottom = body.maxY
        let corners: [(CGPoint, CGPoint?, CGPoint)] = [
            (CGPoint(x: left + r, y: top), nil, CGPoint(x: right - r, y: top)),
            (CGPoint(x: right - r, y: top), CGPoint(x: right, y: top), CGPoint(x: right, y: top + r)),
            (CGPoint(x: right, y: top + r), nil, CGPoint(x: right, y: bottom - r)),
            (CGPoint(x: right, y: bottom - r), CGPoint(x: right, y: bottom), CGPoint(x: right - r, y: bottom)),
            (CGPoint(x: right - r, y: bottom), nil, CGPoint(x: left + r, y: bottom)),
            (CGPoint(x: left + r, y: bottom), CGPoint(x: left, y: bottom), CGPoint(x: left, y: bottom - r)),
            (CGPoint(x: left, y: bottom - r), nil, CGPoint(x: left, y: top + r)),
            (CGPoint(x: left, y: top + r), CGPoint(x: left, y: top), CGPoint(x: left + r, y: top)),
        ]
        var offset: CGFloat = 0
        for (a, c, b) in corners {
            var table: [CGFloat]?
            let pieceLength: CGFloat
            if let control = c {
                var values = [CGFloat](repeating: 0, count: Self.samples + 1)
                for j in 1...Self.samples {
                    let p = ArrowGeometry.pointOnCurve(a, control, b, CGFloat(j - 1) / CGFloat(Self.samples))
                    let q = ArrowGeometry.pointOnCurve(a, control, b, CGFloat(j) / CGFloat(Self.samples))
                    values[j] = values[j - 1] + hypot(q.x - p.x, q.y - p.y)
                }
                table = values
                pieceLength = values[Self.samples]
            } else {
                pieceLength = hypot(b.x - a.x, b.y - a.y)
            }
            pieces.append(Piece(start: a, control: c, end: b, offset: offset, length: pieceLength, table: table))
            offset += pieceLength
        }
        length = offset
    }

    func wrap(_ s: CGFloat) -> CGFloat {
        length <= 0 ? 0 : (s.truncatingRemainder(dividingBy: length) + length).truncatingRemainder(dividingBy: length)
    }

    /// Whether `s` lies strictly inside the range, going clockwise.
    func within(_ s: CGFloat, from: CGFloat, to: CGFloat) -> Bool {
        let d = wrap(s - from)
        return d > 1e-9 && d < to - from - 1e-9
    }

    func at(_ s: CGFloat) -> CGPoint {
        let local = wrap(s)
        var i = 0
        while i < pieces.count - 1, local >= pieces[i].offset + pieces[i].length { i += 1 }
        return point(i, parameter(pieces[i], local - pieces[i].offset))
    }

    /// Adds the outline from `from` to `to` (clockwise, at most one turn): a line or curve for
    /// each piece it covers.
    func walk(from: CGFloat, to: CGFloat, into segments: inout [CalloutPathSegment]) {
        guard to - from > 1e-9 else { return }
        let f = wrap(from)
        let e = f + (to - from)
        for k in 0..<(2 * pieces.count) {
            let piece = pieces[k % pieces.count]
            let pieceStart = piece.offset + (k >= pieces.count ? length : 0)
            let pieceEnd = pieceStart + piece.length
            if pieceEnd < f + 1e-9, !(piece.length <= 1e-9 && pieceStart > f) { continue }
            let t0 = parameter(piece, max(f, pieceStart) - pieceStart)
            let t1 = parameter(piece, min(e, pieceEnd) - pieceStart)
            let end = point(k % pieces.count, t1)
            if let control = piece.control {
                segments.append(CalloutPathSegment(end: end, control: Self.blend(piece.start, control, piece.end, t0, t1)))
            } else {
                segments.append(CalloutPathSegment(end: end))
            }
            if pieceEnd >= e - 1e-9 { return }
        }
    }

    /// The outline distance of the point nearest `tip`, which lies outside the body: on an edge,
    /// or on a corner curve for a tip off a corner.
    func nearest(_ tip: CGPoint) -> CGFloat {
        let top = pieces[0], right = pieces[2]
        let innerLeft = top.start.x, innerRight = top.end.x, innerTop = right.start.y, innerBottom = right.end.y
        let inX = tip.x >= innerLeft && tip.x <= innerRight
        let inY = tip.y >= innerTop && tip.y <= innerBottom
        if inX, tip.y < innerTop { return top.offset + (tip.x - innerLeft) }
        if inY, tip.x > innerRight { return right.offset + (tip.y - innerTop) }
        if inX { return pieces[4].offset + (innerRight - tip.x) }
        if inY { return pieces[6].offset + (innerBottom - tip.y) }
        // Off a corner: the angle from the corner's centre picks the point on its curve.
        let cx = tip.x > innerRight ? innerRight : innerLeft
        let cy = tip.y > innerBottom ? innerBottom : innerTop
        let index: Int, angle: CGFloat
        switch (tip.x > innerRight, tip.y > innerBottom) {
        case (true, false): (index, angle) = (1, atan2(tip.x - cx, cy - tip.y))
        case (true, true): (index, angle) = (3, atan2(tip.y - cy, tip.x - cx))
        case (false, true): (index, angle) = (5, atan2(cx - tip.x, tip.y - cy))
        default: (index, angle) = (7, atan2(cy - tip.y, cx - tip.x))
        }
        let piece = pieces[index]
        return piece.offset + lengthAt(piece, min(max(angle / (.pi / 2), 0), 1))
    }

    private func point(_ index: Int, _ t: CGFloat) -> CGPoint {
        let p = pieces[index]
        if let c = p.control { return ArrowGeometry.pointOnCurve(p.start, c, p.end, t) }
        return CGPoint(x: p.start.x + (p.end.x - p.start.x) * t, y: p.start.y + (p.end.y - p.start.y) * t)
    }

    private func parameter(_ piece: Piece, _ distance: CGFloat) -> CGFloat {
        guard piece.length > 1e-9 else { return 0 }
        guard let table = piece.table else { return min(max(distance / piece.length, 0), 1) }
        // The first index whose length is not below `distance` (the C# binary search's insertion point).
        var lo = 0, hi = table.count
        while lo < hi {
            let mid = (lo + hi) / 2
            if table[mid] < distance { lo = mid + 1 } else { hi = mid }
        }
        if lo < table.count, table[lo] == distance { return CGFloat(lo) / CGFloat(Self.samples) }
        let j = lo
        if j <= 0 { return 0 }
        if j > Self.samples { return 1 }
        let span = table[j] - table[j - 1]
        return (CGFloat(j - 1) + (span > 0 ? (distance - table[j - 1]) / span : 0)) / CGFloat(Self.samples)
    }

    private func lengthAt(_ piece: Piece, _ t: CGFloat) -> CGFloat {
        guard let table = piece.table else { return piece.length * t }
        let x = t * CGFloat(Self.samples)
        let j = min(Self.samples - 1, Int(x))
        return table[j] + (table[j + 1] - table[j]) * (x - CGFloat(j))
    }

    // Control point of the quadratic between parameters t0 and t1 (its blossom).
    private static func blend(_ a: CGPoint, _ c: CGPoint, _ b: CGPoint, _ t0: CGFloat, _ t1: CGFloat) -> CGPoint {
        CGPoint(x: a.x * (1 - t0) * (1 - t1) + c.x * ((1 - t0) * t1 + t0 * (1 - t1)) + b.x * t0 * t1,
                y: a.y * (1 - t0) * (1 - t1) + c.y * ((1 - t0) * t1 + t0 * (1 - t1)) + b.y * t0 * t1)
    }
}

/// Connector pointers for callouts: a line from the bubble's edge to each tip, with optional
/// dashes, taper, bend, and an arrowhead or dot at either end.
enum CalloutConnectorGeometry {
    private static let curveSamples = 64
    private static let capSegments = 8
    private static let dotSegments = 20

    /// Whether a callout of this shape draws connectors; thought bubbles keep their dots.
    static func usesConnectors(shape: CalloutShape, style: CalloutPointerStyle) -> Bool {
        style.isConnector && shape != .thought
    }

    /// The drawing for a callout. Metrics are in image pixels; `fontPixels` sizes automatic
    /// connector widths.
    static func drawing(body: CGRect, tips: [CGPoint], cornerRadius: CGFloat, borderWidth: CGFloat, pointerWidth: CGFloat,
                        shape: CalloutShape, pointer: CalloutPointerStyle, fontPixels: CGFloat) -> CalloutDrawing {
        guard usesConnectors(shape: shape, style: pointer) else {
            let contours = CalloutGeometry.contours(body: body, tips: tips, cornerRadius: cornerRadius,
                                                    pointerWidth: pointerWidth, shape: shape)
            let visible = tips.filter {
                CalloutGeometry.hasPointer(body: body, tip: $0, cornerRadius: cornerRadius, pointerWidth: pointerWidth, shape: shape)
            }.count
            return CalloutDrawing(body: contours, mergeBody: visible > 1, ink: [])
        }
        let plain = CalloutGeometry.contours(body: body, tips: [], cornerRadius: cornerRadius, pointerWidth: pointerWidth, shape: shape)
        let ink = connectors(body: body, tips: tips, cornerRadius: cornerRadius, borderWidth: borderWidth,
                             pointerWidth: pointerWidth, shape: shape, pointer: pointer, fontPixels: fontPixels)
        guard pointer.merged else { return CalloutDrawing(body: plain, mergeBody: false, ink: ink) }
        let merged = plain + ink.map { CalloutPath(start: $0[0], segments: $0.dropFirst().map { CalloutPathSegment(end: $0) }) }
        return CalloutDrawing(body: merged, mergeBody: !ink.isEmpty, ink: [])
    }

    /// Connector polygons for every tip that shows a pointer.
    static func connectors(body: CGRect, tips: [CGPoint], cornerRadius: CGFloat, borderWidth: CGFloat, pointerWidth: CGFloat,
                           shape: CalloutShape, pointer: CalloutPointerStyle, fontPixels: CGFloat) -> [[CGPoint]] {
        guard usesConnectors(shape: shape, style: pointer) else { return [] }
        var result: [[CGPoint]] = []
        for tip in tips {
            // The wedge's size does not apply to connectors; only a zero size would hide them.
            guard CalloutGeometry.hasPointer(body: body, tip: tip, cornerRadius: cornerRadius,
                                             pointerWidth: max(1, pointerWidth), shape: shape) else { continue }
            result += build(body: body, tip: tip, cornerRadius: cornerRadius, borderWidth: borderWidth, shape: shape,
                            style: pointer, width: pointer.resolvedWidth(fontPixels: fontPixels))
        }
        return result
    }

    /// Hit test for any pointer style: the body with its wedges, or the plain body and its connectors.
    static func contains(body: CGRect, tips: [CGPoint], cornerRadius: CGFloat, borderWidth: CGFloat, pointerWidth: CGFloat,
                         shape: CalloutShape, pointer: CalloutPointerStyle, fontPixels: CGFloat,
                         point: CGPoint, tolerance: CGFloat) -> Bool {
        guard usesConnectors(shape: shape, style: pointer) else {
            return CalloutGeometry.contains(body: body, tips: tips, cornerRadius: cornerRadius, pointerWidth: pointerWidth,
                                            shape: shape, point: point, tolerance: tolerance)
        }
        return CalloutGeometry.contains(body: body, tips: [], cornerRadius: cornerRadius, pointerWidth: pointerWidth,
                                        shape: shape, point: point, tolerance: tolerance)
            || connectors(body: body, tips: tips, cornerRadius: cornerRadius, borderWidth: borderWidth,
                          pointerWidth: pointerWidth, shape: shape, pointer: pointer, fontPixels: fontPixels)
                .contains { ArrowGeometry.outlineContains($0, point: point, tolerance: tolerance) }
    }

    /// `CalloutGeometry.visualBounds` grown to cover connectors, whose heads, dots and bends can
    /// reach past the tips. `rotation` is in radians.
    static func visualBounds(body: CGRect, tips: [CGPoint], cornerRadius: CGFloat, borderWidth: CGFloat, pointerWidth: CGFloat,
                             shape: CalloutShape, pointer: CalloutPointerStyle, fontPixels: CGFloat, rotation: CGFloat) -> CGRect {
        let bounds = CalloutGeometry.visualBounds(body: body, tips: tips, cornerRadius: cornerRadius, pointerWidth: pointerWidth,
                                                  rotation: rotation, outlineWidth: borderWidth, shape: shape)
        guard usesConnectors(shape: shape, style: pointer) else { return bounds }
        var left = bounds.minX, top = bounds.minY, right = bounds.maxX, bottom = bounds.maxY
        let pad = pointer.merged ? max(0, borderWidth) / 2 : 0
        let center = CGPoint(x: body.midX, y: body.midY)
        for polygon in connectors(body: body, tips: tips, cornerRadius: cornerRadius, borderWidth: borderWidth,
                                  pointerWidth: pointerWidth, shape: shape, pointer: pointer, fontPixels: fontPixels) {
            for local in polygon {
                let p = RotatableAnnotationGeometry.rotate(local, around: center, by: rotation)
                left = min(left, p.x - pad); top = min(top, p.y - pad)
                right = max(right, p.x + pad); bottom = max(bottom, p.y + pad)
            }
        }
        return CGRect(x: left, y: top, width: right - left, height: bottom - top)
    }

    /// Where the ray from the body's center toward `toward` leaves the body's outline (the
    /// rounded rectangle, or the ellipse for ovals and thought bubbles).
    static func boundaryPoint(body: CGRect, cornerRadius: CGFloat, shape: CalloutShape, toward: CGPoint) -> CGPoint {
        let c = CGPoint(x: body.midX, y: body.midY)
        let d = sub(toward, c)
        guard length(d) >= 1e-9, body.width > 0, body.height > 0 else { return c }
        let hw = body.width / 2, hh = body.height / 2
        if shape != .rectangle {
            return add(c, mul(d, 1 / hypot(d.x / hw, d.y / hh)))
        }
        var t = min(abs(d.x) > 1e-12 ? hw / abs(d.x) : .greatestFiniteMagnitude,
                    abs(d.y) > 1e-12 ? hh / abs(d.y) : .greatestFiniteMagnitude)
        let q = mul(d, t)
        let r = min(max(cornerRadius, 0), min(hw, hh))
        if r > 0, abs(q.x) > hw - r, abs(q.y) > hh - r {
            let k = CGPoint(x: sign(q.x) * (hw - r), y: sign(q.y) * (hh - r))
            let a = dot(d, d)
            let b = -2 * dot(d, k)
            let cc = dot(k, k) - r * r
            let disc = b * b - 4 * a * cc
            if disc >= 0 { t = (-b + sqrt(disc)) / (2 * a) }
        }
        return add(c, mul(d, t))
    }

    /// The filled polygons of one connector, from the body's edge to `tip`.
    static func build(body: CGRect, tip: CGPoint, cornerRadius: CGFloat, borderWidth: CGFloat, shape: CalloutShape,
                      style rawStyle: CalloutPointerStyle, width rawWidth: CGFloat) -> [[CGPoint]] {
        let style = rawStyle.normalized()
        let width = max(0.5, rawWidth)
        let c = CGPoint(x: body.midX, y: body.midY)
        let edge = boundaryPoint(body: body, cornerRadius: cornerRadius, shape: shape, toward: tip)
        let outward = normalize(sub(tip, c), fallback: CGPoint(x: 0, y: 1))
        // A merged connector starts inside the bubble so the union is seamless; a separate one
        // starts on the outside of the border so it touches the outline without covering it.
        let start = style.merged
            ? sub(edge, mul(outward, min(width * 1.5, length(sub(edge, c)) * 0.5)))
            : add(edge, mul(outward, max(0, borderWidth) / 2))
        guard dot(sub(tip, start), outward) > 1 else { return [] }

        let curve = Curve(start: start, control: ArrowGeometry.control(start: start, end: tip, bend: style.bend), end: tip)
        let total = curve.length
        var polygons: [[CGPoint]] = []
        func halfAt(_ s: CGFloat) -> CGFloat { width / 2 * (1 - style.taper * (1 - s / total)) }

        var from: CGFloat = 0, to = total
        let headLength = min(style.headScale * ArrowGeometry.headLength(width: width), 0.45 * total)
        // A dot at the end of a dotted line is only a little larger than the line's own dots.
        let dotRadius = max(width * (style.dash == .dotted ? 0.8 : 1.1), 3) * style.headScale
        switch style.end {
        case .arrow:
            polygons.append(head(tip: tip, direction: normalize(sub(tip, curve.at(total - headLength)), fallback: outward),
                                 length: headLength, merged: style.merged))
            to = total - headLength * cos(ArrowGeometry.headSpread) * 0.9
        case .dot:
            polygons.append(circle(tip, dotRadius))
            to = total - dotRadius * 0.5
        case .none:
            break
        }
        switch style.start {
        case .arrow:
            let startHead = min(style.headScale * ArrowGeometry.headLength(width: width), 0.45 * total)
            polygons.append(head(tip: start, direction: normalize(sub(start, curve.at(startHead)), fallback: mul(outward, -1)),
                                 length: startHead, merged: style.merged))
            from = startHead * cos(ArrowGeometry.headSpread) * 0.9
        case .dot:
            polygons.append(circle(start, dotRadius))
            from = dotRadius * 0.5
        case .none:
            break
        }
        guard to > from else { return oriented(polygons) }

        switch style.dash {
        case .dashed:
            let dash = max(3 * width, 6)
            let gap = max(2 * width, 4)
            var s = from
            while s < to {
                polygons.append(ribbon(curve, from: s, to: min(to, s + dash), half: halfAt, roundStart: false, roundEnd: false))
                s += dash + gap
            }
        case .dotted:
            let spacing = max(2.5 * width, 6)
            let clear = spacing - width
            // Keep the same clear space next to an end dot or head as between the dots, and start
            // a separate line's first dot on the outline instead of across it.
            let first = style.start == .none ? (style.merged ? from : from + width / 2)
                : from + (style.start == .dot ? dotRadius * 0.5 : 0) + clear + width / 2
            let last = style.end == .dot ? to - dotRadius * 0.5 - clear - width / 2
                : style.end == .none ? to - width / 2 : to
            if last <= first {
                if style.end == .none { polygons.append(circle(curve.at(first), max(0.5, halfAt(first)))) }
                break
            }
            let count = max(1, Int(((last - first) / spacing).rounded(.toNearestOrEven)))
            let step = (last - first) / CGFloat(count)
            for i in 0...count {
                let s = first + CGFloat(i) * step
                polygons.append(circle(curve.at(s), max(0.5, halfAt(s))))
            }
        case .solid:
            polygons.append(ribbon(curve, from: from, to: to, half: halfAt,
                                   roundStart: style.start == .none && !style.merged, roundEnd: style.end == .none))
        }
        return oriented(polygons)
    }

    private static func head(tip: CGPoint, direction: CGPoint, length: CGFloat, merged: Bool) -> [CGPoint] {
        let angle = atan2(direction.y, direction.x)
        // A merged head is a little wider so it reads as an arrow beside the thick shaft.
        let spread = ArrowGeometry.headSpread * (merged ? 1.35 : 1)
        return [
            CGPoint(x: tip.x - length * cos(angle + spread), y: tip.y - length * sin(angle + spread)),
            tip,
            CGPoint(x: tip.x - length * cos(angle - spread), y: tip.y - length * sin(angle - spread)),
        ]
    }

    private static func circle(_ center: CGPoint, _ radius: CGFloat) -> [CGPoint] {
        (0..<dotSegments).map {
            let a = 2 * CGFloat.pi * CGFloat($0) / CGFloat(dotSegments)
            return CGPoint(x: center.x + radius * cos(a), y: center.y + radius * sin(a))
        }
    }

    private static func ribbon(_ curve: Curve, from: CGFloat, to: CGFloat, half: (CGFloat) -> CGFloat,
                               roundStart: Bool, roundEnd: Bool) -> [CGPoint] {
        let stations = [from] + curve.lengths.filter { $0 > from && $0 < to } + [to]
        var left: [CGPoint] = [], right: [CGPoint] = []
        for s in stations {
            let p = curve.at(s)
            let n = normal(curve.tangent(at: s))
            let h = half(s)
            left.append(sub(p, mul(n, h)))
            right.append(add(p, mul(n, h)))
        }
        var points = left
        if roundEnd { addCap(&points, center: curve.at(to), direction: curve.tangent(at: to), half: half(to)) }
        points += right.reversed()
        if roundStart { addCap(&points, center: curve.at(from), direction: mul(curve.tangent(at: from), -1), half: half(from)) }
        return points
    }

    /// A half circle around `center`, from the left of travel to the right.
    private static func addCap(_ points: inout [CGPoint], center: CGPoint, direction: CGPoint, half: CGFloat) {
        let n = normal(direction)
        for j in 1..<capSegments {
            let phi = CGFloat.pi * CGFloat(j) / CGFloat(capSegments)
            points.append(add(sub(center, mul(n, half * cos(phi))), mul(direction, half * sin(phi))))
        }
    }

    /// Winds every polygon the same way, so a nonzero fill unions overlapping pieces.
    private static func oriented(_ polygons: [[CGPoint]]) -> [[CGPoint]] {
        polygons.map { polygon in
            var area: CGFloat = 0
            var j = polygon.count - 1
            for i in 0..<polygon.count {
                area += (polygon[j].x - polygon[i].x) * (polygon[j].y + polygon[i].y)
                j = i
            }
            return area < 0 ? polygon.reversed() : polygon
        }
    }

    /// A quadratic curve sampled by arc length.
    private struct Curve {
        let points: [CGPoint]
        let lengths: [CGFloat]

        init(start: CGPoint, control: CGPoint, end: CGPoint) {
            var points: [CGPoint] = [], lengths: [CGFloat] = []
            for i in 0...CalloutConnectorGeometry.curveSamples {
                let p = ArrowGeometry.pointOnCurve(start, control, end, CGFloat(i) / CGFloat(CalloutConnectorGeometry.curveSamples))
                lengths.append(i == 0 ? 0 : lengths[i - 1] + hypot(p.x - points[i - 1].x, p.y - points[i - 1].y))
                points.append(p)
            }
            self.points = points
            self.lengths = lengths
        }

        var length: CGFloat { lengths[lengths.count - 1] }

        func at(_ s: CGFloat) -> CGPoint {
            let i = index(s)
            let span = lengths[i + 1] - lengths[i]
            let f = span > 1e-12 ? min(max((s - lengths[i]) / span, 0), 1) : 0
            return CGPoint(x: points[i].x + (points[i + 1].x - points[i].x) * f, y: points[i].y + (points[i + 1].y - points[i].y) * f)
        }

        func tangent(at s: CGFloat) -> CGPoint {
            let i = index(s)
            return CalloutConnectorGeometry.normalize(CalloutConnectorGeometry.sub(points[i + 1], points[i]),
                                                     fallback: CGPoint(x: 1, y: 0))
        }

        // The C# `Array.BinarySearch` index: an exact match, or the last length below `s`.
        private func index(_ s: CGFloat) -> Int {
            var lo = 0, hi = lengths.count
            while lo < hi {
                let mid = (lo + hi) / 2
                if lengths[mid] < s { lo = mid + 1 } else { hi = mid }
            }
            let i = lo < lengths.count && lengths[lo] == s ? lo : lo - 1
            return min(max(i, 0), CalloutConnectorGeometry.curveSamples - 1)
        }
    }

    private static func normal(_ d: CGPoint) -> CGPoint { CGPoint(x: -d.y, y: d.x) }
    fileprivate static func normalize(_ v: CGPoint, fallback: CGPoint) -> CGPoint {
        let l = length(v)
        return l > 1e-9 ? mul(v, 1 / l) : fallback
    }
    private static func length(_ v: CGPoint) -> CGFloat { sqrt(v.x * v.x + v.y * v.y) }
    private static func dot(_ a: CGPoint, _ b: CGPoint) -> CGFloat { a.x * b.x + a.y * b.y }
    private static func add(_ a: CGPoint, _ b: CGPoint) -> CGPoint { CGPoint(x: a.x + b.x, y: a.y + b.y) }
    fileprivate static func sub(_ a: CGPoint, _ b: CGPoint) -> CGPoint { CGPoint(x: a.x - b.x, y: a.y - b.y) }
    private static func mul(_ a: CGPoint, _ k: CGFloat) -> CGPoint { CGPoint(x: a.x * k, y: a.y * k) }
    private static func sign(_ v: CGFloat) -> CGFloat { v > 0 ? 1 : v < 0 ? -1 : 0 }
}

/// A callout annotation's drawing in source-image pixels. Tips are stored normalized in image
/// space (already rotated with the body); the geometry works in the body's unrotated frame.
enum CalloutRenderer {
    struct Metrics {
        var body: CGRect
        var tips: [CGPoint]
        var cornerRadius: CGFloat
        var borderWidth: CGFloat
        var pointerWidth: CGFloat
        var fontPixels: CGFloat
        var rotation: CGFloat
        var shape: CalloutShape
        var pointer: CalloutPointerStyle

        var center: CGPoint { CGPoint(x: body.midX, y: body.midY) }

        /// From the body's unrotated frame to image pixels.
        var rotationTransform: CGAffineTransform {
            CGAffineTransform(translationX: center.x, y: center.y).rotated(by: rotation).translatedBy(x: -center.x, y: -center.y)
        }
    }

    /// `imageSize` is the source image in pixels.
    static func metrics(_ annotation: ScreenshotAnnotation, imageSize: CGSize) -> Metrics {
        let scale = imageSize.width / 800
        let body = CalloutTextLayout.bodyRect(for: annotation,
                                              rect: RotatableAnnotationGeometry.scaledRect(annotation.rect, in: imageSize),
                                              scale: scale)
        let center = CGPoint(x: body.midX, y: body.midY)
        let tips = annotation.tool == .callout ? annotation.points.map {
            RotatableAnnotationGeometry.rotate(CGPoint(x: $0.x * imageSize.width, y: $0.y * imageSize.height),
                                               around: center, by: -annotation.rotation)
        } : []
        return Metrics(body: body, tips: tips, cornerRadius: annotation.textBoxStyle.cornerRadius * scale,
                       borderWidth: annotation.textBoxStyle.borderWidth * scale,
                       pointerWidth: annotation.calloutPointerWidth * scale, fontPixels: annotation.fontSize * scale,
                       rotation: annotation.rotation, shape: annotation.calloutShape,
                       pointer: annotation.tool == .callout ? annotation.calloutPointer : .wedge)
    }

    static func drawing(_ m: Metrics) -> CalloutDrawing {
        CalloutConnectorGeometry.drawing(body: m.body, tips: m.tips, cornerRadius: m.cornerRadius, borderWidth: m.borderWidth,
                                         pointerWidth: m.pointerWidth, shape: m.shape, pointer: m.pointer,
                                         fontPixels: m.fontPixels)
    }

    /// The body and connector ink in image pixels, then through `transform` (to view points,
    /// for example).
    static func paths(_ annotation: ScreenshotAnnotation, imageSize: CGSize,
                      transform: CGAffineTransform = .identity) -> (body: CGPath, ink: CGPath?) {
        let m = metrics(annotation, imageSize: imageSize)
        let drawing = drawing(m)
        let t = m.rotationTransform.concatenating(transform)
        return (drawing.bodyPath(transform: t), drawing.inkPath(transform: t))
    }

    /// A connector that is not part of the bubble uses the bubble's outline color, or its fill
    /// when it has no visible outline.
    static func inkColor(_ style: TextBoxStyle) -> Color {
        let borderAlpha = NSColor(style.borderColor).usingColorSpace(.sRGB)?.alphaComponent ?? 0
        return style.borderWidth > 0 && borderAlpha > 0 ? style.borderColor : style.backgroundColor
    }

    /// Visual bounds in image pixels, including the outline, wedges, dots and connectors.
    static func visualBounds(_ annotation: ScreenshotAnnotation, imageSize: CGSize) -> CGRect {
        let m = metrics(annotation, imageSize: imageSize)
        return CalloutConnectorGeometry.visualBounds(body: m.body, tips: m.tips, cornerRadius: m.cornerRadius,
                                                     borderWidth: m.borderWidth, pointerWidth: m.pointerWidth, shape: m.shape,
                                                     pointer: m.pointer, fontPixels: m.fontPixels, rotation: m.rotation)
    }

    /// Whether an image-pixel point is on the drawn callout or within `tolerance` of it.
    static func contains(_ annotation: ScreenshotAnnotation, imageSize: CGSize, point: CGPoint, tolerance: CGFloat) -> Bool {
        let m = metrics(annotation, imageSize: imageSize)
        let local = RotatableAnnotationGeometry.rotate(point, around: m.center, by: -m.rotation)
        return CalloutConnectorGeometry.contains(body: m.body, tips: m.tips, cornerRadius: m.cornerRadius,
                                                 borderWidth: m.borderWidth, pointerWidth: m.pointerWidth, shape: m.shape,
                                                 pointer: m.pointer, fontPixels: m.fontPixels, point: local,
                                                 tolerance: tolerance + m.borderWidth / 2)
    }

    /// Whether the tip at `index` shows a pointer.
    static func tipIsVisible(_ annotation: ScreenshotAnnotation, imageSize: CGSize, index: Int) -> Bool {
        let m = metrics(annotation, imageSize: imageSize)
        guard m.tips.indices.contains(index) else { return false }
        let width = CalloutConnectorGeometry.usesConnectors(shape: m.shape, style: m.pointer) ? max(1, m.pointerWidth) : m.pointerWidth
        return CalloutGeometry.hasPointer(body: m.body, tip: m.tips[index], cornerRadius: m.cornerRadius,
                                          pointerWidth: width, shape: m.shape)
    }
}

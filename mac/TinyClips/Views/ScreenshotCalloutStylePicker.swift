import SwiftUI

/// The Look tiles (outline weight and pointer), the Palette group menu and its color chips, for
/// text and callouts. Shared ids with Windows; see `CalloutStyles`.
struct CalloutStylePicker: View {
    @ObservedObject var viewModel: ScreenshotEditorViewModel

    var body: some View {
        let looks = viewModel.calloutLooks
        let selectedLook = viewModel.selectedCalloutLookID
        let palette = viewModel.currentCalloutPalette
        let primary = Array(looks.prefix(CalloutStyles.primaryLookCount))
        let more = Array(looks.dropFirst(CalloutStyles.primaryLookCount))
        VStack(alignment: .leading, spacing: 6) {
            HStack {
                Text("Look").font(.caption).foregroundStyle(.secondary).accessibilityHidden(true)
                Spacer()
                if selectedLook == nil {
                    Text("Custom").font(.caption).foregroundStyle(.secondary)
                }
            }
            HStack(spacing: 4) {
                ForEach(primary) { look in
                    lookButton(look, palette: palette, selected: look.id == selectedLook)
                }
                if !more.isEmpty {
                    Menu {
                        ForEach(more) { look in
                            Button {
                                viewModel.applyCalloutLook(look)
                            } label: {
                                if look.id == selectedLook {
                                    Label(look.name, systemImage: "checkmark")
                                } else {
                                    Text(look.name)
                                }
                            }
                        }
                    } label: {
                        Image(systemName: "ellipsis")
                            .frame(width: 22, height: 34)
                    }
                    .menuStyle(.borderlessButton)
                    .menuIndicator(.hidden)
                    .fixedSize()
                    .help("More looks")
                    .accessibilityLabel("More looks")
                    .accessibilityValue(more.first { $0.id == selectedLook }?.name ?? "")
                }
            }

            paletteSection
        }
    }

    private func lookButton(_ look: CalloutLook, palette: CalloutPalette, selected: Bool) -> some View {
        let preview = viewModel.calloutPreview(look: look, palette: palette)
        return Button {
            viewModel.applyCalloutLook(look)
        } label: {
            CalloutStyleTile(shape: viewModel.inspectorCalloutShape, style: preview.style, text: preview.text,
                             pointer: preview.pointer, plain: look.plain)
                .frame(width: 44, height: 34)
                .padding(2)
                .overlay {
                    RoundedRectangle(cornerRadius: 7)
                        .strokeBorder(selected ? Color.accentColor : Color.primary.opacity(0.12), lineWidth: selected ? 2 : 1)
                }
        }
        .buttonStyle(.plain)
        .help(look.name)
        .accessibilityLabel("\(look.name) look")
        .accessibilityValue(selected ? "Selected" : "Not selected")
        .accessibilityAddTraits(selected ? .isSelected : [])
    }

    @ViewBuilder
    private var paletteSection: some View {
        let groups = viewModel.calloutPaletteGroups
        let groupID = viewModel.selectedCalloutPaletteGroupID
        let selectedPalette = viewModel.selectedCalloutPaletteID
        let group = groups.first { $0.id == groupID } ?? groups[0]
        HStack {
            Text("Palette").font(.caption).foregroundStyle(.secondary).accessibilityHidden(true)
            Spacer()
            Menu(group.name) {
                ForEach(groups) { candidate in
                    Button {
                        // Picking a group applies its first palette, so the chips below follow.
                        if let first = candidate.palettes.first { viewModel.applyCalloutPalette(first) }
                    } label: {
                        if candidate.id == group.id {
                            Label(candidate.name, systemImage: "checkmark")
                        } else {
                            Text(candidate.name)
                        }
                    }
                }
            }
            .menuStyle(.borderlessButton)
            .controlSize(.small)
            .fixedSize()
            .accessibilityLabel("Palette group")
            .accessibilityValue(group.name)
        }
        LazyVGrid(columns: Array(repeating: GridItem(.fixed(24), spacing: 4), count: 8), alignment: .leading, spacing: 4) {
            ForEach(group.palettes) { palette in
                let selected = palette.id == selectedPalette
                Button {
                    viewModel.applyCalloutPalette(palette)
                } label: {
                    PaletteChip(palette: palette)
                        .frame(width: 22, height: 22)
                        .overlay {
                            Circle().strokeBorder(selected ? Color.accentColor : .clear, lineWidth: 2).padding(-2)
                        }
                }
                .buttonStyle(.plain)
                .help(palette.name)
                .accessibilityLabel("\(palette.name) palette")
                .accessibilityValue(selected ? "Selected" : "Not selected")
                .accessibilityAddTraits(selected ? .isSelected : [])
            }
        }
    }
}

/// A palette as a chip: its fill with its outline, and a text-colored dot.
private struct PaletteChip: View {
    let palette: CalloutPalette

    var body: some View {
        ZStack {
            Circle().fill(palette.fill.color)
            Circle().strokeBorder(palette.outline.color, lineWidth: 1.5)
            Circle().fill(palette.text.color).frame(width: 7, height: 7)
        }
        // A neutral ring keeps white chips visible in both appearances.
        .overlay(Circle().strokeBorder(Color.primary.opacity(0.15), lineWidth: 0.5))
    }
}

/// A small callout (or text box) drawn with the real geometry: a look tile or a pointer chip.
struct CalloutStyleTile: View {
    let shape: CalloutShape?
    let style: TextBoxStyle
    let text: Color
    let pointer: CalloutPointerStyle
    var plain = false

    var body: some View {
        Canvas { context, size in
            guard !plain else {
                context.draw(Text("Aa").font(.system(size: 13, weight: .semibold)).foregroundColor(text),
                             at: CGPoint(x: size.width / 2, y: size.height / 2))
                return
            }
            let drawing = Self.drawing(shape: shape, style: style, pointer: pointer, size: size)
            let body = Path(drawing.bodyPath())
            context.fill(body, with: .color(style.backgroundColor))
            if style.borderWidth > 0 {
                context.stroke(body, with: .color(style.borderColor),
                               style: StrokeStyle(lineWidth: min(style.borderWidth, 2.5), lineJoin: .round))
            }
            if let ink = drawing.inkPath() {
                context.fill(Path(ink), with: .color(CalloutRenderer.inkColor(style)))
            }
            let bubble = Self.body(shape: shape, size: size)
            context.draw(Text("Aa").font(.system(size: 10, weight: .semibold)).foregroundColor(text),
                         at: CGPoint(x: bubble.midX, y: bubble.midY))
        }
        .accessibilityHidden(true)
    }

    private static func body(shape: CalloutShape?, size: CGSize) -> CGRect {
        shape == nil
            ? CGRect(x: 6, y: size.height / 2 - 9, width: size.width - 12, height: 18)
            : CGRect(x: size.width * 0.3, y: 3, width: size.width * 0.64, height: size.height * 0.52)
    }

    /// The tile's geometry. Connector widths and ends are set for the tile's size rather than the
    /// font: the pointer is a little shorter than the room allows, and dot ends are pulled back
    /// so they reach as far as an arrowhead.
    static func drawing(shape: CalloutShape?, style: TextBoxStyle, pointer: CalloutPointerStyle, size: CGSize) -> CalloutDrawing {
        let body = body(shape: shape, size: size)
        guard let shape else {
            return CalloutDrawing(body: CalloutGeometry.contours(body: body, tips: [], cornerRadius: 5, pointerWidth: 0,
                                                                 shape: .rectangle), mergeBody: false, ink: [])
        }
        var tip = CGPoint(x: size.width * 0.13, y: size.height * 0.87)
        // About 13% shorter than the full reach to the corner.
        let base = CGPoint(x: body.midX, y: body.midY)
        tip = CGPoint(x: base.x + (tip.x - base.x) * 0.87, y: base.y + (tip.y - base.y) * 0.87)
        var tilePointer = pointer
        if tilePointer.isConnector {
            tilePointer.width = tilePointer.merged ? 3.5 : 1.5
            if tilePointer.end == .dot {
                let pull: CGFloat = 0.12
                tip = CGPoint(x: tip.x + (base.x - tip.x) * pull, y: tip.y + (base.y - tip.y) * pull)
            }
        }
        return CalloutConnectorGeometry.drawing(body: body, tips: [tip], cornerRadius: shape == .rectangle ? 5 : 0,
                                                borderWidth: min(style.borderWidth, 2.5), pointerWidth: 9, shape: shape,
                                                pointer: tilePointer, fontPixels: 12)
    }
}

/// Pointer style: a preset menu with chips drawn like the look tiles, and the details.
struct CalloutPointerControls: View {
    @ObservedObject var viewModel: ScreenshotEditorViewModel
    @State private var isExpanded: Bool

    init(viewModel: ScreenshotEditorViewModel, detailsExpanded: Bool = false) {
        self.viewModel = viewModel
        _isExpanded = State(initialValue: detailsExpanded)
    }

    var body: some View {
        let pointer = viewModel.calloutPointerForInspector
        let preset = pointer.preset
        let style = viewModel.textBoxStyleForInspector()
        let text = viewModel.selectedCallout?.color ?? viewModel.defaultTextAppearance.textColor
        VStack(alignment: .leading, spacing: 6) {
            Text("Pointer").font(.caption).foregroundStyle(.secondary).accessibilityHidden(true)
            HStack(spacing: 4) {
                ForEach(CalloutPointerPreset.choices, id: \.self) { choice in
                    let selected = choice == preset
                    Button {
                        viewModel.setCalloutPointerPreset(choice)
                    } label: {
                        CalloutStyleTile(shape: viewModel.inspectorCalloutShape ?? .rectangle, style: style, text: text,
                                         pointer: .preset(choice))
                            .frame(width: 30, height: 26)
                            .padding(1)
                            .overlay {
                                RoundedRectangle(cornerRadius: 6)
                                    .strokeBorder(selected ? Color.accentColor : Color.primary.opacity(0.12),
                                                  lineWidth: selected ? 2 : 1)
                            }
                    }
                    .buttonStyle(.plain)
                    .help(choice.label)
                    .accessibilityLabel("\(choice.label) pointer")
                    .accessibilityValue(selected ? "Selected" : "Not selected")
                    .accessibilityAddTraits(selected ? .isSelected : [])
                }
            }
            if preset == .custom {
                Text("Custom pointer").font(.caption).foregroundStyle(.secondary)
            }
            DisclosureGroup("Pointer details", isExpanded: $isExpanded) {
                details(pointer)
                    .padding(.top, 6)
            }
        }
    }

    @ViewBuilder
    private func details(_ pointer: CalloutPointerStyle) -> some View {
        let isConnector = pointer.isConnector
        VStack(alignment: .leading, spacing: 8) {
            Toggle("Part of bubble", isOn: Binding(
                get: { !isConnector || pointer.merged },
                set: { merged in update { $0.kind = .connector; $0.merged = merged } }
            ))
            .disabled(!isConnector)
            .help("Fill and outline the line with the bubble. Off, it is drawn in the outline color.")
            Picker("Line", selection: Binding(get: { isConnector ? pointer.dash : .solid },
                                              set: { dash in update { $0.kind = .connector; $0.dash = dash } })) {
                ForEach(CalloutLineDash.allCases, id: \.self) { Text($0.label).tag($0) }
            }
            .disabled(!isConnector)
            Picker("Tip end", selection: Binding(get: { pointer.end },
                                                 set: { end in update { $0.kind = .connector; $0.end = end } })) {
                ForEach(CalloutLineEnd.allCases, id: \.self) { Text($0.label).tag($0) }
            }
            .disabled(!isConnector)
            Picker("Bubble end", selection: Binding(get: { pointer.start },
                                                    set: { start in update { $0.kind = .connector; $0.start = start } })) {
                ForEach(CalloutLineEnd.allCases, id: \.self) { Text($0.label).tag($0) }
            }
            .disabled(!isConnector)
            slider("Width", value: pointer.width, range: 0...CalloutPointerStyle.maximumWidth,
                   display: pointer.width > 0 ? "\(Int(pointer.width.rounded())) px" : "Auto") { value in
                update { $0.width = value.rounded() }
            }
            slider("Taper", value: pointer.taper, range: 0...1, display: "\(Int((pointer.taper * 100).rounded()))%") { value in
                update { $0.taper = value }
            }
            slider("Bend", value: pointer.bend, range: -CalloutPointerStyle.maximumBend...CalloutPointerStyle.maximumBend,
                   display: "\(Int((pointer.bend * 100).rounded()))%") { value in
                update { $0.bend = abs(value) < 0.02 ? 0 : value }
            }
            slider("End size", value: pointer.headScale, range: CalloutPointerStyle.headScaleRange,
                   display: String(format: "%.2g×", pointer.headScale)) { value in
                update { $0.headScale = value }
            }
        }
        .disabled(!isConnector)
    }

    private func update(_ change: (inout CalloutPointerStyle) -> Void) {
        var pointer = viewModel.calloutPointerForInspector
        if !pointer.isConnector {
            // Details start from a plain line when the wedge is chosen.
            pointer = .arrow
        }
        change(&pointer)
        viewModel.setCalloutPointer(pointer)
    }

    private func slider(_ label: String, value: CGFloat, range: ClosedRange<CGFloat>, display: String,
                        set: @escaping (CGFloat) -> Void) -> some View {
        VStack(alignment: .leading, spacing: 2) {
            HStack {
                Text(label).font(.caption)
                Spacer()
                Text(display).font(.caption.monospacedDigit()).foregroundStyle(.secondary)
            }
            Slider(value: Binding(get: { Double(value) }, set: { set(CGFloat($0)) }),
                   in: Double(range.lowerBound)...Double(range.upperBound)) { editing in
                viewModel.setAdjustingCalloutPointer(editing)
            }
            .accessibilityLabel("Pointer \(label.lowercased())")
            .accessibilityValue(display)
        }
    }
}

/// The selected callout's arrows: which one the keys and pointer buttons move, add and remove.
struct CalloutArrowControls: View {
    @ObservedObject var viewModel: ScreenshotEditorViewModel

    var body: some View {
        let count = viewModel.selectedCallout?.points.count ?? 0
        let active = viewModel.activeCalloutTip
        VStack(alignment: .leading, spacing: 6) {
            HStack {
                Text("Arrows").font(.caption).foregroundStyle(.secondary)
                Spacer()
                Text(count == 0 ? "None" : active.map { "\($0 + 1) of \(count)" } ?? "\(count)")
                    .font(.caption.monospacedDigit())
                    .foregroundStyle(.secondary)
                    .accessibilityHidden(true)
            }
            HStack(spacing: 6) {
                Button { viewModel.selectCalloutArrow(backwards: true) } label: { Image(systemName: "chevron.left") }
                    .disabled(count < 2)
                    .help("Previous arrow ([)")
                    .accessibilityLabel("Previous arrow")
                Button { viewModel.selectCalloutArrow() } label: { Image(systemName: "chevron.right") }
                    .disabled(count < 2)
                    .help("Next arrow (])")
                    .accessibilityLabel("Next arrow")
                Button { viewModel.addDefaultCalloutArrow() } label: { Label("Add", systemImage: "plus") }
                    .disabled(count >= CalloutGeometry.maximumTips)
                    .help("Add an arrow (+)")
                    .accessibilityLabel("Add arrow")
                Button { viewModel.removeSelectedCalloutArrow() } label: { Label("Remove", systemImage: "minus") }
                    .disabled(viewModel.selectedCalloutTip == nil)
                    .help("Remove the selected arrow (Delete)")
                    .accessibilityLabel("Remove selected arrow")
            }
            .controlSize(.small)
            .accessibilityElement(children: .contain)
            .accessibilityLabel("Callout arrows")
            .accessibilityValue(count == 0 ? "No arrows" : active.map { "Arrow \($0 + 1) of \(count)" } ?? "\(count) arrows")
        }
    }
}

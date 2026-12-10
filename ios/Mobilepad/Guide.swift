import SwiftUI
import UIKit

/// "How to set up": shown once on first launch and kept behind a button on the connection screen.
/// The iPhone only connects over Wi‑Fi, so the guide is about the other half: the companion on the
/// computer (or the sysmodule on the Switch).
struct SetupGuideView: View {
    static let seenKey = "setupGuideSeen"
    static let releases = "github.com/pedropasinn/Mobilepad/releases"

    @Environment(\.palette) private var palette
    @Environment(\.dismiss) private var dismiss
    @State private var copied = false

    var body: some View {
        VStack(spacing: 0) {
            HStack {
                Text("How to set up").font(.title2.bold())
                Spacer()
                Button("Got it") { dismiss() }
                    .buttonStyle(OutlineButtonStyle())
                    .accessibilityIdentifier("guide-done")
            }
            .padding(.horizontal, 24)
            .padding(.vertical, 14)

            ScrollView {
                VStack(alignment: .leading, spacing: 14) {
                    Text("The iPhone connects over Wi‑Fi to a small program on the computer, the companion. It is what creates the controller that games see.")
                        .foregroundColor(palette.muted)

                    step(1, "On the computer, download the companion") {
                        Text("For Windows or Linux, from the Releases page:").foregroundColor(palette.muted)
                        Text(verbatim: Self.releases).font(.body.monospaced()).textSelection(.enabled)
                        Button(copied ? "Copied" : "Copy the address") {
                            UIPasteboard.general.string = "https://" + Self.releases
                            copied = true
                        }
                        .buttonStyle(OutlineButtonStyle())
                        .accessibilityIdentifier("guide-copy")
                    }
                    step(2, "Open the companion") {
                        Text("Windows also needs the ViGEmBus driver; Linux needs one udev rule. Both are explained on that page.")
                            .foregroundColor(palette.muted)
                    }
                    step(3, "Use the same Wi‑Fi network") {
                        Text("The iPhone and the computer must be on the same network.").foregroundColor(palette.muted)
                    }
                    step(4, "Connect from this app") {
                        Text("Scan the companion's QR code with the Camera, or tap Search the network. Allow Local Network access when iOS asks.")
                            .foregroundColor(palette.muted)
                    }

                    VStack(alignment: .leading, spacing: 6) {
                        Label { Text(verbatim: "Nintendo Switch").bold() } icon: { Image(systemName: "gamecontroller") }
                        Text("With Atmosphère, start the Mobilepad sysmodule on the console and tap Search the network.")
                            .foregroundColor(palette.muted)
                    }
                    .padding(14)
                    .frame(maxWidth: .infinity, alignment: .leading)
                    .background(RoundedRectangle(cornerRadius: 14).fill(palette.surface))
                    .overlay(RoundedRectangle(cornerRadius: 14).stroke(palette.outline))

                    Text("USB cable and Bluetooth are only in the Android app.")
                        .font(.footnote).foregroundColor(palette.faint)
                }
                .padding(.horizontal, 24)
                .padding(.bottom, 24)
                .frame(maxWidth: 640, alignment: .leading)
                .frame(maxWidth: .infinity)
            }
        }
        .foregroundColor(palette.text)
        .background(palette.background.ignoresSafeArea())
        .onDisappear { UserDefaults.standard.set(true, forKey: Self.seenKey) }
    }

    private func step<Content: View>(_ number: Int, _ title: LocalizedStringKey, @ViewBuilder content: () -> Content) -> some View {
        HStack(alignment: .top, spacing: 14) {
            Text(verbatim: "\(number)")
                .font(.headline)
                .frame(width: 32, height: 32)
                .background(Circle().fill(Palette.accent.opacity(0.85)))
            VStack(alignment: .leading, spacing: 8) {
                Text(title).font(.headline)
                content()
            }
            Spacer(minLength: 0)
        }
        .padding(14)
        .background(RoundedRectangle(cornerRadius: 14).fill(palette.surface))
        .overlay(RoundedRectangle(cornerRadius: 14).stroke(palette.outline))
    }
}

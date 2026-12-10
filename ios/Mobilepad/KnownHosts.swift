import Foundation

/// Computers this phone has connected to, most recent first, so the next connection is one tap.
/// Stored as one line per host: "name\thost\tport". Same rules as the Android app.
enum KnownHosts {
    static let limit = 4
    /// Name of a host that answered without one (QR code or typed address).
    static let unnamed = "Mobilepad"
    static let storageKey = "knownHosts"

    static func decode(_ text: String) -> [FoundHost] {
        text.split(separator: "\n").compactMap { line in
            let parts = line.split(separator: "\t", omittingEmptySubsequences: false).map(String.init)
            guard parts.count >= 3, let port = UInt16(parts[2]),
                  !parts[0].trimmingCharacters(in: .whitespaces).isEmpty,
                  !parts[1].trimmingCharacters(in: .whitespaces).isEmpty else { return nil }
            return FoundHost(name: parts[0], host: parts[1], port: port)
        }
    }

    static func encode(_ hosts: [FoundHost]) -> String {
        hosts.map { host in
            let name = host.name.replacingOccurrences(of: "\t", with: " ").replacingOccurrences(of: "\n", with: " ")
            return "\(name)\t\(host.host)\t\(host.port)"
        }.joined(separator: "\n")
    }

    /// [host] goes first. It replaces the entry at the same address and the one with the same name
    /// (the computer got another address); an unnamed host keeps the name already known for its address.
    static func remember(_ known: [FoundHost], _ host: FoundHost) -> [FoundHost] {
        let sameAddress = known.first { $0.host == host.host && $0.port == host.port }
        let named = (host.name == unnamed && sameAddress != nil)
            ? FoundHost(name: sameAddress!.name, host: host.host, port: host.port) : host
        let rest = known.filter {
            !(($0.host == named.host && $0.port == named.port) || (named.name != unnamed && $0.name == named.name))
        }
        return Array(([named] + rest).prefix(limit))
    }

    /// Remembered computers first, then the ones a search found that are not among them.
    static func merge(_ known: [FoundHost], _ found: [FoundHost]) -> [FoundHost] {
        known + found.filter { f in
            !known.contains { ($0.host == f.host && $0.port == f.port) || (f.name != unnamed && $0.name == f.name) }
        }
    }

    /// "host:port" as the connection reports it; nil when it is not that.
    static func hostAndPort(_ text: String) -> (String, UInt16)? {
        guard let colon = text.lastIndex(of: ":"), let port = UInt16(text[text.index(after: colon)...]) else { return nil }
        let host = String(text[..<colon])
        return host.isEmpty ? nil : (host, port)
    }

    /// Saves a successful connection to [address] ("host:port"), named [name] when it came from a search.
    static func rememberConnection(address: String, name: String?, hostKind: String, defaults: UserDefaults = .standard) {
        guard let address = hostAndPort(address) else { return }
        let (host, port) = address
        let label = name ?? (hostKind == "Switch" ? "Nintendo Switch" : unnamed)
        let known = decode(defaults.string(forKey: storageKey) ?? "")
        defaults.set(encode(remember(known, FoundHost(name: label, host: host, port: port))), forKey: storageKey)
    }
}

import XCTest
@testable import Mobilepad

final class KnownHostsTests: XCTestCase {
    private let book = FoundHost(name: "galaxybook", host: "10.0.0.26", port: 47800)
    private let desk = FoundHost(name: "desktop", host: "10.0.0.40", port: 47800)

    func testRoundTrip() {
        XCTAssertEqual(KnownHosts.decode(KnownHosts.encode([book, desk])), [book, desk])
        XCTAssertEqual(KnownHosts.decode(""), [])
        XCTAssertEqual(KnownHosts.decode("broken line"), [])
    }

    func testMostRecentFirstWithoutDuplicates() {
        XCTAssertEqual(KnownHosts.remember([desk, book], book), [book, desk])
        XCTAssertEqual(KnownHosts.remember([], book), [book])
    }

    func testNewAddressReplacesTheSameName() {
        let moved = FoundHost(name: "galaxybook", host: "10.0.0.77", port: 47800)
        XCTAssertEqual(KnownHosts.remember([book, desk], moved), [moved, desk])
    }

    func testUnnamedKeepsTheKnownName() {
        let qr = FoundHost(name: KnownHosts.unnamed, host: book.host, port: book.port)
        XCTAssertEqual(KnownHosts.remember([desk, book], qr), [book, desk])
    }

    func testKeepsAtMostTheLimit() {
        let many = (1...6).map { FoundHost(name: "pc\($0)", host: "10.0.0.\($0)", port: 47800) }
        let known = many.reduce([FoundHost]()) { KnownHosts.remember($0, $1) }
        XCTAssertEqual(known.count, KnownHosts.limit)
        XCTAssertEqual(known.first, many.last)
    }

    func testMergePutsRememberedFirstWithoutRepeats() {
        let other = FoundHost(name: "Nintendo Switch", host: "10.0.0.50", port: 47800)
        XCTAssertEqual(KnownHosts.merge([book], [other, book]), [book, other])
    }

    func testHostAndPort() {
        XCTAssertEqual(KnownHosts.hostAndPort("10.0.0.26:47800")?.0, "10.0.0.26")
        XCTAssertEqual(KnownHosts.hostAndPort("10.0.0.26:47800")?.1, 47800)
        XCTAssertNil(KnownHosts.hostAndPort("10.0.0.26"))
        XCTAssertNil(KnownHosts.hostAndPort(":47800"))
    }

    func testRememberConnectionNamesASwitch() {
        let defaults = UserDefaults(suiteName: "KnownHostsTests")!
        defaults.removePersistentDomain(forName: "KnownHostsTests")
        KnownHosts.rememberConnection(address: "10.0.0.50:47800", name: nil, hostKind: "Switch", defaults: defaults)
        KnownHosts.rememberConnection(address: "10.0.0.26:47800", name: "galaxybook", hostKind: "Linux", defaults: defaults)
        let saved = KnownHosts.decode(defaults.string(forKey: KnownHosts.storageKey) ?? "")
        XCTAssertEqual(saved.map(\.name), ["galaxybook", "Nintendo Switch"])
    }
}

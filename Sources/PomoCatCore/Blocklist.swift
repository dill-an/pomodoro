import Foundation

/// Sites that make the cat angry. "youtube.com" covers its subdomains; "reddit.com/r/all" covers one part of a site.
public struct Blocklist: Equatable, Sendable {
    public struct Rule: Equatable, Sendable {
        public let host: String
        public let path: String

        public init?(_ text: String) {
            guard let (host, path) = Blocklist.split(text), host.contains(".") else { return nil }
            self.host = host
            self.path = path
        }

        public var text: String { host + path }
    }

    public static let suggested = ["youtube.com", "x.com", "twitter.com", "reddit.com", "instagram.com",
                                   "tiktok.com", "facebook.com", "netflix.com"]

    public private(set) var rules: [Rule] = []

    /// Lines that aren't sites are dropped, as are repeats.
    public init(lines: [String]) {
        for rule in lines.compactMap(Rule.init) where !rules.contains(rule) { rules.append(rule) }
    }

    public var lines: [String] { rules.map(\.text) }

    public func matches(_ address: String) -> Bool {
        let lower = address.lowercased()
        guard lower.hasPrefix("http://") || lower.hasPrefix("https://"), let (host, path) = Self.split(address) else { return false }
        return rules.contains { rule in
            (host == rule.host || host.hasSuffix("." + rule.host))
                && (rule.path.isEmpty || path == rule.path || path.hasPrefix(rule.path + "/"))
        }
    }

    private static func split(_ text: String) -> (host: String, path: String)? {
        let trimmed = text.trimmingCharacters(in: .whitespacesAndNewlines).lowercased()
        guard !trimmed.isEmpty, !trimmed.contains(where: \.isWhitespace),
              let parts = URLComponents(string: trimmed.contains("://") ? trimmed : "https://" + trimmed),
              var host = parts.host, !host.isEmpty else { return nil }
        if host.hasSuffix(".") { host.removeLast() }
        if host.hasPrefix("www.") { host.removeFirst(4) }
        var path = parts.path
        while path.hasSuffix("/") { path.removeLast() }
        return (host, path)
    }
}

import Foundation

/// Looks on GitHub for a newer Mac version. It has its own releases ("mac-v1.2.3"), next to the Windows and Android ones.
enum Updates {
    struct Release: Equatable { let version: String, page: URL }

    static let current = Bundle.main.object(forInfoDictionaryKey: "CFBundleShortVersionString") as? String ?? "0"
    static let repo = "MundoBadiPT/Autoclicker"

    private struct Item: Decodable { let tag_name: String, html_url: String, draft: Bool, prerelease: Bool }

    static func newest(_ done: @escaping (Result<Release, Error>) -> Void) {
        var ask = URLRequest(url: URL(string: "https://api.github.com/repos/\(repo)/releases?per_page=50")!, timeoutInterval: 20)
        ask.setValue("application/vnd.github+json", forHTTPHeaderField: "Accept")
        URLSession.shared.dataTask(with: ask) { data, _, error in
            let result = Result { () throws -> Release in
                if let error { throw error }
                guard let best = pick(try JSONDecoder().decode([Item].self, from: data ?? Data())) else { throw URLError(.resourceUnavailable) }
                return best
            }
            DispatchQueue.main.async { done(result) }
        }.resume()
    }

    private static func pick(_ all: [Item]) -> Release? {
        all.filter { !$0.draft && !$0.prerelease && $0.tag_name.hasPrefix("mac-v") }
            .compactMap { i in URL(string: i.html_url).map { Release(version: String(i.tag_name.dropFirst(5)), page: $0) } }
            .max { isNewer($1.version, than: $0.version) }
    }
}

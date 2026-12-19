import Foundation
import CoreGraphics
import ImageIO

enum FetchFailure: Error {
    case empty, invalid, missing, limit, connection, account, basic
}

struct Frame {
    let image: CGImage
    let pixels: Data
    // Bounds in the unmodified 300 × 300 canvas, measured from the top left.
    let visible: CGRect
}

extension Frame {
    init(_ bytes: Data) throws {
        guard bytes.count < 2_000_000, bytes.starts(with: [137,80,78,71,13,10,26,10]),
              let src = CGImageSourceCreateWithData(bytes as CFData, nil),
              CGImageSourceGetCount(src) == 1,
              let props = CGImageSourceCopyPropertiesAtIndex(src, 0, nil) as? [String: Any],
              props[kCGImagePropertyPixelWidth as String] as? Int == 300,
              props[kCGImagePropertyPixelHeight as String] as? Int == 300,
              let cg = CGImageSourceCreateImageAtIndex(src, 0, nil),
              CGImageSourceGetStatusAtIndex(src, 0) == .statusComplete,
              let context = CGContext(data: nil, width: 300, height: 300, bitsPerComponent: 8,
                bytesPerRow: 1200, space: CGColorSpaceCreateDeviceRGB(),
                bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue | CGBitmapInfo.byteOrder32Big.rawValue),
              let raw = context.data else { throw FetchFailure.invalid }
        let canvas = CGRect(x: 0, y: 0, width: 300, height: 300)
        context.clear(canvas)
        context.draw(cg, in: canvas)
        let p = raw.assumingMemoryBound(to: UInt8.self)
        var left = 300, top = 300, right = -1, bottom = -1
        for i in 0..<90000 where p[4*i+3] != 0 {
            let x = i % 300, y = i / 300
            left = min(left, x); top = min(top, y)
            right = max(right, x); bottom = max(bottom, y)
        }
        guard right >= 0 else { throw FetchFailure.empty }
        guard let decoded = context.makeImage() else { throw FetchFailure.invalid }
        image = decoded
        pixels = Data(bytes: raw, count: 360000)
        visible = CGRect(x: left, y: top, width: right-left+1, height: bottom-top+1)
    }
}

private final class NoRedirects: NSObject, URLSessionTaskDelegate, @unchecked Sendable {
    func urlSession(_ session: URLSession, task: URLSessionTask,
                    willPerformHTTPRedirection response: HTTPURLResponse, newRequest request: URLRequest,
                    completionHandler: @escaping (URLRequest?) -> Void) { completionHandler(nil) }
}

final class Source: @unchecked Sendable {
    private static let host = "open.api.nexon.com"
    private static let look = "/static/maplestory/character/look/"
    private let session: URLSession
    private let lock = NSLock()
    private var location: URLComponents?
    private var closed = false

    init() {
        let config = URLSessionConfiguration.ephemeral
        config.urlCache = nil
        config.httpCookieStorage = nil
        config.httpShouldSetCookies = false
        config.urlCredentialStorage = nil
        config.requestCachePolicy = .reloadIgnoringLocalCacheData
        config.timeoutIntervalForRequest = 10
        config.timeoutIntervalForResource = 16
        config.waitsForConnectivity = false
        config.httpMaximumConnectionsPerHost = 1
        session = URLSession(configuration: config, delegate: NoRedirects(), delegateQueue: nil)
    }

    private static func validToken(_ s: String) -> Bool {
        !s.isEmpty && s.utf8.allSatisfy {
            (48...57).contains($0) || (65...90).contains($0) || (97...122).contains($0) || $0 == 45 || $0 == 95
        }
    }

    func connect() async throws {
        try lock.withLock {
            guard !closed else { throw CancellationError() }
            location = nil
        }
        struct Entry: Decodable { let name: String, world: String, ocid: String }
        struct First: Decodable {
            let entry: Entry
            init(from decoder: Decoder) throws {
                var list = try decoder.unkeyedContainer()
                entry = try list.decode(Entry.self)
            }
        }
        struct Basic: Decodable { let character_name: String, world_name: String, character_image: String }
        let root = FileManager.default.homeDirectoryForCurrentUser
            .appendingPathComponent("Documents/Mygits/mapleapi", isDirectory: true)
        guard let entries = try? Data(contentsOf: root.appendingPathComponent("watched_characters.json")),
              let first = try? JSONDecoder().decode(First.self, from: entries).entry,
              !first.name.isEmpty, !first.world.isEmpty, first.ocid.utf8.count <= 256,
              Self.validToken(first.ocid),
              let key = try? String(contentsOf: root.appendingPathComponent("nexon_api_key.txt"),
                                    encoding: .utf8).trimmingCharacters(in: .whitespacesAndNewlines),
              (1...512).contains(key.utf8.count), key.utf8.allSatisfy({ (33...126).contains($0) })
        else { throw FetchFailure.account }

        var api = URLComponents()
        api.scheme = "https"; api.host = Self.host; api.path = "/maplestory/v1/character/basic"
        api.queryItems = [URLQueryItem(name: "ocid", value: first.ocid)]
        guard let url = api.url else { throw FetchFailure.basic }
        var request = URLRequest(url: url)
        request.setValue(key, forHTTPHeaderField: "x-nxopen-api-key")
        let data = try await fetch(request, basic: true)
        guard let info = try? JSONDecoder().decode(Basic.self, from: data),
              info.character_name == first.name, info.world_name == first.world,
              let c = URLComponents(string: info.character_image),
              c.scheme == "https", c.host == Self.host,
              c.user == nil, c.password == nil, c.port == nil, c.fragment == nil,
              c.percentEncodedPath.hasPrefix(Self.look),
              Self.validToken(String(c.percentEncodedPath.dropFirst(Self.look.count)))
        else { throw FetchFailure.basic }
        // Keep only the validated image path. Never reuse the authenticated request.
        var base = URLComponents()
        base.scheme = "https"; base.host = Self.host; base.path = c.percentEncodedPath
        try lock.withLock {
            guard !closed else { throw CancellationError() }
            location = base
        }
    }

    func load(_ action: String) async throws -> Frame {
        guard var c = lock.withLock({ location }) else { throw FetchFailure.basic }
        c.queryItems = [URLQueryItem(name: "action", value: action), URLQueryItem(name: "emotion", value: "E00")]
        guard let url = c.url else { throw FetchFailure.invalid }
        let bytes = try await fetch(URLRequest(url: url), basic: false)
        return try Frame(bytes)
    }

    private func fetch(_ request: URLRequest, basic: Bool) async throws -> Data {
        try Task.checkCancellation()
        let result: (Data, URLResponse)
        do {
            result = try await session.data(for: request)
        } catch {
            if Task.isCancelled || lock.withLock({ closed }) { throw CancellationError() }
            throw FetchFailure.connection
        }
        try Task.checkCancellation()
        guard let http = result.1 as? HTTPURLResponse else { throw FetchFailure.connection }
        switch http.statusCode {
        case 200 where !result.0.isEmpty: return result.0
        case 429: throw FetchFailure.limit
        case 401, 403: throw basic ? FetchFailure.account : FetchFailure.missing
        case 500...599, 408: throw FetchFailure.connection
        default: throw basic ? FetchFailure.basic : FetchFailure.missing
        }
    }

    func close() {
        lock.withLock { closed = true; location = nil }
        session.invalidateAndCancel()
    }
}

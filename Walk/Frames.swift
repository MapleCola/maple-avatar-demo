import Foundation
import CoreGraphics
import ImageIO

enum WalkFailure: Error {
    case account, connection, limit, basic, image, duplicate, display
    var reason: String {
        switch self {
        case .account: return "기존 등록 정보나 API 키를 확인할 수 없습니다."
        case .connection: return "넥슨에 연결할 수 없습니다. 인터넷 연결을 확인해 주세요."
        case .limit: return "넥슨 API 호출 한도에 도달했습니다. 잠시 후 다시 시도해 주세요."
        case .basic: return "선택한 캐릭터의 기본 정보를 확인하지 못했습니다."
        case .image: return "서기와 걷기 이미지 7장을 모두 읽지 못했습니다."
        case .duplicate: return "동작별 이미지에 차이가 부족해 걸음을 재생하지 않았습니다."
        case .display: return "캐릭터를 표시할 화면을 찾지 못했습니다."
        }
    }
}

struct Selection {
    let key: String
    let name: String
    let world: String?
    let ocid: String?

    static func registered() throws -> Self {
        struct Entry: Decodable { let name: String, world: String, ocid: String }
        let root = FileManager.default.homeDirectoryForCurrentUser
            .appendingPathComponent("Documents/Mygits/mapleapi", isDirectory: true)
        // Only decode the first item. No scanning for other playable characters.
        struct First: Decodable {
            let entry: Entry
            init(from decoder: Decoder) throws {
                var items = try decoder.unkeyedContainer()
                entry = try items.decode(Entry.self)
            }
        }
        guard let entries = try? Data(contentsOf: root.appendingPathComponent("watched_characters.json")),
              let first = try? JSONDecoder().decode(First.self, from: entries).entry,
              !first.name.isEmpty, !first.world.isEmpty, validID(first.ocid),
              let key = try? String(contentsOf: root.appendingPathComponent("nexon_api_key.txt"),
                                    encoding: .utf8).trimmingCharacters(in: .whitespacesAndNewlines)
        else { throw WalkFailure.account }
        return Selection(key: key, name: first.name, world: first.world, ocid: first.ocid)
    }
    static func validID(_ s: String) -> Bool {
        (1...256).contains(s.utf8.count) && s.utf8.allSatisfy {
            (48...57).contains($0) || (65...90).contains($0) || (97...122).contains($0) || $0 == 45 || $0 == 95
        }
    }
    func check() throws {
        guard (1...512).contains(key.utf8.count), key.utf8.allSatisfy({ (33...126).contains($0) }),
              !name.isEmpty, name.count <= 32 else { throw WalkFailure.account }
    }
}

// Pixel coordinates in the original canvas, with the origin at its top left.
struct Frame {
    let image: CGImage
    let pixels: Data
    let visible: CGRect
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
              let raw = context.data else { throw WalkFailure.image }
        context.draw(cg, in: CGRect(x: 0, y: 0, width: 300, height: 300))
        let p = raw.assumingMemoryBound(to: UInt8.self)
        var left = 300, top = 300, right = -1, bottom = -1, solid = 0, empty = 0
        for i in 0..<90000 {
            let alpha = p[4*i+3]
            if alpha == 0 { empty += 1; continue }
            if alpha > 64 { solid += 1 }
            let x = i % 300, y = i / 300
            left = min(left,x); top = min(top,y)
            right = max(right,x); bottom = max(bottom,y)
        }
        guard solid > 100, empty > 100, let decoded = context.makeImage() else { throw WalkFailure.image }
        image = decoded
        pixels = Data(bytes: raw, count: 360000)
        visible = CGRect(x: left, y: top, width: right-left+1, height: bottom-top+1)
    }
}

struct WalkSet {
    // Indexed as stand 0,1,2 then walk 0,1,2,3.
    let frames: [Frame]
    let extent: CGRect
    init(_ frames: [Frame]) throws {
        guard frames.count == 7 else { throw WalkFailure.image }
        let idle = Set(frames.prefix(3).map(\.pixels))
        let walk = Set(frames.suffix(4).map(\.pixels))
        guard idle.count == 3, walk.count == 4, idle.isDisjoint(with: walk) else { throw WalkFailure.duplicate }
        self.frames = frames
        extent = frames.reduce(CGRect.null) { $0.union($1.visible) }
    }
}

private final class NoRedirects: NSObject, URLSessionTaskDelegate, @unchecked Sendable {
    func urlSession(_ session: URLSession, task: URLSessionTask,
                    willPerformHTTPRedirection response: HTTPURLResponse, newRequest request: URLRequest,
                    completionHandler: @escaping (URLRequest?) -> Void) { completionHandler(nil) }
}

enum Nexon {
    static let host = "open.api.nexon.com"
    static let look = "/static/maplestory/character/look/"
    static let actions = ["A00.0","A00.1","A00.2","A02.0","A02.1","A02.2","A02.3"]

    static func imageURL(_ raw: String, action: String) throws -> URL {
        guard var c = URLComponents(string: raw), c.scheme == "https", c.host == host,
              c.user == nil, c.password == nil, c.port == nil, c.fragment == nil,
              c.percentEncodedPath.hasPrefix(look), actions.contains(action) else { throw WalkFailure.image }
        let token = c.percentEncodedPath.dropFirst(look.count)
        guard !token.isEmpty, token.utf8.allSatisfy({ (48...57).contains($0) || (65...90).contains($0)
            || (97...122).contains($0) || $0 == 45 || $0 == 95 }) else { throw WalkFailure.image }
        c.queryItems = [URLQueryItem(name: "action", value: action), URLQueryItem(name: "emotion", value: "E00")]
        guard let url = c.url else { throw WalkFailure.image }
        return url
    }

    static func load(_ input: Selection, progress: @escaping @MainActor (Int) -> Void) async throws -> WalkSet {
        try input.check()
        let config = URLSessionConfiguration.ephemeral
        config.urlCache = nil
        config.httpCookieStorage = nil
        config.httpShouldSetCookies = false
        config.urlCredentialStorage = nil
        config.requestCachePolicy = .reloadIgnoringLocalCacheData
        config.timeoutIntervalForRequest = 10
        config.timeoutIntervalForResource = 16
        config.waitsForConnectivity = false
        let session = URLSession(configuration: config, delegate: NoRedirects(), delegateQueue: nil)
        defer { session.invalidateAndCancel() }
        func fetch(_ url: URL, authenticated: Bool) async throws -> Data {
            try Task.checkCancellation()
            var request = URLRequest(url: url)
            if authenticated {
                guard url.host == host, url.scheme == "https",
                      ["/maplestory/v1/id", "/maplestory/v1/character/basic"].contains(url.path)
                else { throw WalkFailure.basic }
                request.setValue(input.key, forHTTPHeaderField: "x-nxopen-api-key")
            }
            let (data, response) = try await session.data(for: request)
            guard let http = response as? HTTPURLResponse else { throw WalkFailure.connection }
            switch http.statusCode {
            case 200: return data
            case 429: throw WalkFailure.limit
            case 401 where authenticated, 403 where authenticated: throw WalkFailure.account
            case 500...599: throw WalkFailure.connection
            default: throw authenticated ? WalkFailure.basic : WalkFailure.image
            }
        }
        func api(_ path: String, _ field: String, _ value: String) async throws -> [String: Any] {
            var c = URLComponents()
            c.scheme = "https"; c.host = host; c.path = "/maplestory/v1/" + path
            c.queryItems = [URLQueryItem(name: field, value: value)]
            guard let url = c.url else { throw WalkFailure.basic }
            let data = try await fetch(url, authenticated: true)
            guard let obj = try? JSONSerialization.jsonObject(with: data) as? [String: Any] else {
                throw WalkFailure.basic
            }
            return obj
        }
        var id = input.ocid
        if id == nil { id = try await api("id", "character_name", input.name)["ocid"] as? String }
        guard let id, Selection.validID(id) else { throw WalkFailure.basic }
        let info = try await api("character/basic", "ocid", id)
        guard info["character_name"] as? String == input.name,
              input.world == nil || info["world_name"] as? String == input.world,
              let raw = info["character_image"] as? String else { throw WalkFailure.basic }
        await progress(0)
        var frames = [Frame]()
        for action in actions {
            let url = try imageURL(raw, action: action)
            let data = try await fetch(url, authenticated: false)
            frames.append(try Frame(data))
            await progress(frames.count)
        }
        return try WalkSet(frames)
    }
}

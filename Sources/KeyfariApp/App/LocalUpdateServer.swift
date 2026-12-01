// SPDX-License-Identifier: GPL-3.0-only

import Foundation
import KeyfariCore
import Network
import Security

/// Ephemeral loopback-only HTTP server that hands an already downloaded, EdDSA-verified DMG to Sparkle.
///
/// Sparkle 2.8+ rejects `file://` URLs for security, while allowing local networking (`127.0.0.1`)
/// when `NSAllowsLocalNetworking` is enabled. Serving the pre-downloaded DMG on a random loopback port
/// behind an unguessable per-session token lets Sparkle run its full signature verification, DMG mount,
/// extraction, bundle validation, atomic replacement and relaunch without re-downloading over the internet.
final class LocalUpdateServer: @unchecked Sendable {
    enum ServerError: Error {
        case failedToStart
        case missingPort
    }

    private let queue: DispatchQueue
    private let listener: NWListener
    private let staged: StagedUpdate
    private let archiveURL: URL
    private let appcastPath: String
    private let archivePath: String
    private let appcastXML: Data

    let feedURL: URL

    static func start(staged: StagedUpdate, archiveURL: URL) async throws -> LocalUpdateServer {
        let queue = DispatchQueue(label: "app.keyfari.Keyfari.local-update-server")
        let token = randomToken()
        let appcastPath = "/\(token)/appcast.xml"
        let archivePath = "/\(token)/\(staged.fileName)"

        let parameters = NWParameters.tcp
        parameters.requiredLocalEndpoint = .hostPort(host: .ipv4(.loopback), port: .any)
        parameters.acceptLocalOnly = true
        let listener = try NWListener(using: parameters)

        let port: UInt16 = try await withCheckedThrowingContinuation { continuation in
            let resumed = LockedFlag()
            listener.stateUpdateHandler = { state in
                switch state {
                case .ready:
                    guard resumed.markIfUnset() else { return }
                    if let rawPort = listener.port?.rawValue, rawPort != 0 {
                        continuation.resume(returning: rawPort)
                    } else {
                        continuation.resume(throwing: ServerError.missingPort)
                    }
                case .failed(let error):
                    guard resumed.markIfUnset() else { return }
                    continuation.resume(throwing: error)
                case .cancelled:
                    guard resumed.markIfUnset() else { return }
                    continuation.resume(throwing: ServerError.failedToStart)
                default:
                    break
                }
            }
            listener.start(queue: queue)
        }

        guard let feedURL = URL(string: "http://127.0.0.1:\(port)\(appcastPath)"),
            let enclosureURL = URL(string: "http://127.0.0.1:\(port)\(archivePath)")
        else {
            listener.cancel()
            throw ServerError.failedToStart
        }

        let appcastXML = AppcastFeed.renderSingleItemAppcast(for: staged.item, localEnclosureURL: enclosureURL, fileSize: staged.fileSize)
        let server = LocalUpdateServer(
            queue: queue,
            listener: listener,
            staged: staged,
            archiveURL: archiveURL,
            appcastPath: appcastPath,
            archivePath: archivePath,
            appcastXML: appcastXML,
            feedURL: feedURL
        )
        listener.newConnectionHandler = { [weak server] connection in
            server?.handle(connection)
        }
        return server
    }

    private init(
        queue: DispatchQueue,
        listener: NWListener,
        staged: StagedUpdate,
        archiveURL: URL,
        appcastPath: String,
        archivePath: String,
        appcastXML: Data,
        feedURL: URL
    ) {
        self.queue = queue
        self.listener = listener
        self.staged = staged
        self.archiveURL = archiveURL
        self.appcastPath = appcastPath
        self.archivePath = archivePath
        self.appcastXML = appcastXML
        self.feedURL = feedURL
    }

    func stop() {
        listener.stateUpdateHandler = nil
        listener.newConnectionHandler = nil
        listener.cancel()
    }

    deinit {
        stop()
    }

    private func handle(_ connection: NWConnection) {
        connection.start(queue: queue)
        receiveRequest(on: connection, buffer: Data())
    }

    private func receiveRequest(on connection: NWConnection, buffer: Data) {
        connection.receive(minimumIncompleteLength: 1, maximumLength: 16 * 1024) { [weak self] data, _, isComplete, error in
            guard let self else {
                connection.cancel()
                return
            }
            if error != nil {
                connection.cancel()
                return
            }
            var accumulated = buffer
            if let data { accumulated.append(data) }
            let separator = Data("\r\n\r\n".utf8)
            if accumulated.range(of: separator) != nil || isComplete || accumulated.count > 16 * 1024 {
                self.respond(to: accumulated, on: connection)
            } else {
                self.receiveRequest(on: connection, buffer: accumulated)
            }
        }
    }

    private func respond(to requestData: Data, on connection: NWConnection) {
        guard let text = String(data: requestData, encoding: .utf8),
            let requestLine = text.components(separatedBy: "\r\n").first
        else {
            sendSimple(status: "400 Bad Request", contentType: "text/plain", body: Data(), on: connection)
            return
        }
        let parts = requestLine.split(separator: " ")
        guard parts.count >= 2 else {
            sendSimple(status: "400 Bad Request", contentType: "text/plain", body: Data(), on: connection)
            return
        }
        let method = String(parts[0]).uppercased()
        let rawPath = String(parts[1]).split(separator: "?", maxSplits: 1).first.map(String.init) ?? ""
        guard method == "GET" || method == "HEAD" else {
            sendSimple(status: "405 Method Not Allowed", contentType: "text/plain", body: Data(), on: connection)
            return
        }

        if rawPath == appcastPath {
            let body = method == "HEAD" ? Data() : appcastXML
            sendHeadersAndData(
                status: "200 OK",
                contentType: "application/xml; charset=utf-8",
                contentLength: UInt64(appcastXML.count),
                body: body,
                on: connection
            )
            return
        }

        if rawPath == archivePath {
            guard let handle = try? FileHandle(forReadingFrom: archiveURL) else {
                sendSimple(status: "404 Not Found", contentType: "text/plain", body: Data(), on: connection)
                return
            }
            let headers =
                "HTTP/1.1 200 OK\r\n"
                + "Content-Type: application/octet-stream\r\n"
                + "Content-Length: \(staged.fileSize)\r\n"
                + "Accept-Ranges: none\r\n"
                + "Connection: close\r\n\r\n"
            connection.send(
                content: Data(headers.utf8),
                completion: .contentProcessed { [weak self] error in
                    if error != nil || method == "HEAD" {
                        try? handle.close()
                        connection.cancel()
                        return
                    }
                    self?.streamFile(handle: handle, on: connection)
                }
            )
            return
        }

        sendSimple(status: "404 Not Found", contentType: "text/plain", body: Data(), on: connection)
    }

    private func streamFile(handle: FileHandle, on connection: NWConnection) {
        let chunkSize = 256 * 1024
        let chunk = (try? handle.read(upToCount: chunkSize)) ?? Data()
        if chunk.isEmpty {
            try? handle.close()
            connection.send(
                content: nil, contentContext: .finalMessage, isComplete: true,
                completion: .contentProcessed { _ in
                    connection.cancel()
                })
            return
        }
        connection.send(
            content: chunk,
            completion: .contentProcessed { [weak self] error in
                if error != nil {
                    try? handle.close()
                    connection.cancel()
                    return
                }
                self?.streamFile(handle: handle, on: connection)
            }
        )
    }

    private func sendSimple(status: String, contentType: String, body: Data, on connection: NWConnection) {
        sendHeadersAndData(status: status, contentType: contentType, contentLength: UInt64(body.count), body: body, on: connection)
    }

    private func sendHeadersAndData(status: String, contentType: String, contentLength: UInt64, body: Data, on connection: NWConnection) {
        let headers =
            "HTTP/1.1 \(status)\r\n"
            + "Content-Type: \(contentType)\r\n"
            + "Content-Length: \(contentLength)\r\n"
            + "Connection: close\r\n\r\n"
        var payload = Data(headers.utf8)
        payload.append(body)
        connection.send(
            content: payload, contentContext: .finalMessage, isComplete: true,
            completion: .contentProcessed { _ in
                connection.cancel()
            })
    }

    private static func randomToken() -> String {
        var bytes = [UInt8](repeating: 0, count: 24)
        let status = SecRandomCopyBytes(kSecRandomDefault, bytes.count, &bytes)
        if status != errSecSuccess {
            var rng = SystemRandomNumberGenerator()
            for index in bytes.indices {
                bytes[index] = UInt8.random(in: 0...255, using: &rng)
            }
        }
        return bytes.map { String(format: "%02x", $0) }.joined()
    }
}

private final class LockedFlag: @unchecked Sendable {
    private let lock = NSLock()
    private var isSet = false

    func markIfUnset() -> Bool {
        lock.lock()
        defer { lock.unlock() }
        if isSet { return false }
        isSet = true
        return true
    }
}

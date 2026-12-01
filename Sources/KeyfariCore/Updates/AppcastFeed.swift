// SPDX-License-Identifier: GPL-3.0-only

import Foundation

/// One full-release item parsed from a Sparkle appcast feed.
public struct AppcastItem: Sendable, Equatable, Codable {
    public let version: UpdateVersion
    public let shortVersion: String
    public let enclosureURL: URL
    public let edSignature: String
    public let length: UInt64?
    public let minimumSystemVersion: UpdateVersion?
    public let maximumSystemVersion: UpdateVersion?
    public let minimumUpdateVersion: UpdateVersion?
    public let hardwareRequirements: Set<String>
    public let channel: String?
    public let operatingSystem: String?
    public let isInformationOnly: Bool
    public let releaseNotesHTML: String?
    public let releaseURL: URL?

    public init(
        version: UpdateVersion,
        shortVersion: String,
        enclosureURL: URL,
        edSignature: String,
        length: UInt64? = nil,
        minimumSystemVersion: UpdateVersion? = nil,
        maximumSystemVersion: UpdateVersion? = nil,
        minimumUpdateVersion: UpdateVersion? = nil,
        hardwareRequirements: Set<String> = [],
        channel: String? = nil,
        operatingSystem: String? = nil,
        isInformationOnly: Bool = false,
        releaseNotesHTML: String? = nil,
        releaseURL: URL? = nil
    ) {
        self.version = version
        self.shortVersion = shortVersion
        self.enclosureURL = enclosureURL
        self.edSignature = edSignature
        self.length = length
        self.minimumSystemVersion = minimumSystemVersion
        self.maximumSystemVersion = maximumSystemVersion
        self.minimumUpdateVersion = minimumUpdateVersion
        self.hardwareRequirements = hardwareRequirements
        self.channel = channel
        self.operatingSystem = operatingSystem
        self.isInformationOnly = isInformationOnly
        self.releaseNotesHTML = releaseNotesHTML
        self.releaseURL = releaseURL
    }

    /// Plain-text summary extracted from embedded HTML release notes, for native dialogs.
    public var plainReleaseNotes: String? {
        guard let html = releaseNotesHTML else { return nil }
        let withBullets =
            html
            .replacingOccurrences(of: "(?i)<li[^>]*>", with: "• ", options: .regularExpression)
            .replacingOccurrences(of: "(?i)</(li|p|h[1-6]|div|tr)>", with: "\n", options: .regularExpression)
            .replacingOccurrences(of: "(?i)<br\\s*/?>", with: "\n", options: .regularExpression)
        let stripped = withBullets.replacingOccurrences(of: "<[^>]+>", with: "", options: .regularExpression)
        let decoded =
            stripped
            .replacingOccurrences(of: "&amp;", with: "&")
            .replacingOccurrences(of: "&lt;", with: "<")
            .replacingOccurrences(of: "&gt;", with: ">")
            .replacingOccurrences(of: "&quot;", with: "\"")
            .replacingOccurrences(of: "&#x27;", with: "'")
            .replacingOccurrences(of: "&#39;", with: "'")
            .replacingOccurrences(of: "&apos;", with: "'")
        let lines =
            decoded
            .components(separatedBy: .newlines)
            .map { $0.trimmingCharacters(in: .whitespacesAndNewlines) }
            .filter { !$0.isEmpty }
        return lines.isEmpty ? nil : lines.joined(separator: "\n")
    }
}

/// Environment constraints used to select the latest compatible full update target.
public struct UpdateEnvironment: Sendable, Equatable {
    public let currentVersion: UpdateVersion
    public let osVersion: UpdateVersion
    public let architecture: String
    public let allowedChannels: Set<String>

    public init(
        currentVersion: UpdateVersion,
        osVersion: UpdateVersion,
        architecture: String,
        allowedChannels: Set<String> = []
    ) {
        self.currentVersion = currentVersion
        self.osVersion = osVersion
        self.architecture = architecture.lowercased()
        self.allowedChannels = allowedChannels
    }
}

/// Parses Sparkle RSS 2.0 appcast XML and selects the latest compatible full target.
public enum AppcastFeed {
    public enum ParseError: Error, Equatable {
        case invalidXML
    }

    /// Parses all full-release items from appcast XML bytes.
    ///
    /// Delta enclosures (`<sparkle:deltas>`) are intentionally ignored so selection always
    /// targets a full release package (allowing direct upgrades such as v1 -> v4).
    public static func parse(_ data: Data) throws -> [AppcastItem] {
        let delegate = AppcastXMLParserDelegate()
        let parser = XMLParser(data: data)
        parser.shouldProcessNamespaces = false
        parser.delegate = delegate
        guard parser.parse(), !delegate.failed else {
            throw ParseError.invalidXML
        }
        return delegate.items
    }

    /// Returns true if the item is a valid, signed, compatible macOS full target strictly newer
    /// than `environment.currentVersion`.
    public static func isCompatibleFullTarget(_ item: AppcastItem, for environment: UpdateEnvironment) -> Bool {
        guard !item.isInformationOnly else { return false }
        guard item.version > environment.currentVersion else { return false }

        // Only accept macOS items (Sparkle defaults to macOS when `sparkle:os` is omitted).
        if let os = item.operatingSystem?.trimmingCharacters(in: .whitespacesAndNewlines).lowercased(),
            !os.isEmpty, os != "macos", os != "osx"
        {
            return false
        }

        // Only default channel unless explicitly opted in.
        if let channel = item.channel?.trimmingCharacters(in: .whitespacesAndNewlines),
            !channel.isEmpty, !environment.allowedChannels.contains(channel)
        {
            return false
        }

        // Only HTTPS remote enclosures with a valid 64-byte base64 EdDSA signature.
        guard item.enclosureURL.scheme?.lowercased() == "https" else { return false }
        guard let sigData = Data(base64Encoded: item.edSignature), sigData.count == 64 else { return false }

        if let minOS = item.minimumSystemVersion, environment.osVersion < minOS {
            return false
        }
        if let maxOS = item.maximumSystemVersion, environment.osVersion > maxOS {
            return false
        }
        if let minUpdate = item.minimumUpdateVersion, environment.currentVersion < minUpdate {
            return false
        }
        if item.hardwareRequirements.contains("arm64"), environment.architecture != "arm64" {
            return false
        }
        return true
    }

    /// Selects the highest-version compatible full update target from the parsed appcast items.
    public static func selectLatestCompatible(from items: [AppcastItem], for environment: UpdateEnvironment) -> AppcastItem? {
        items
            .filter { isCompatibleFullTarget($0, for: environment) }
            .max { lhs, rhs in lhs.version < rhs.version }
    }

    /// Builds a minimal single-item Sparkle appcast XML pointing at a local verified enclosure URL.
    public static func renderSingleItemAppcast(for item: AppcastItem, localEnclosureURL: URL, fileSize: UInt64) -> Data {
        func escape(_ text: String) -> String {
            text
                .replacingOccurrences(of: "&", with: "&amp;")
                .replacingOccurrences(of: "<", with: "&lt;")
                .replacingOccurrences(of: ">", with: "&gt;")
                .replacingOccurrences(of: "\"", with: "&quot;")
                .replacingOccurrences(of: "'", with: "&apos;")
        }
        let minOSLine: String
        if let minOS = item.minimumSystemVersion {
            minOSLine = "      <sparkle:minimumSystemVersion>\(escape(minOS.rawValue))</sparkle:minimumSystemVersion>\n"
        } else {
            minOSLine = ""
        }
        let linkLine: String
        if let releaseURL = item.releaseURL {
            linkLine = "      <link>\(escape(releaseURL.absoluteString))</link>\n"
        } else {
            linkLine = ""
        }
        let xml = """
            <?xml version="1.0" encoding="utf-8"?>
            <rss version="2.0" xmlns:sparkle="http://www.andymatuschak.org/xml-namespaces/sparkle">
              <channel>
                <title>Keyfari</title>
                <item>
                  <title>\(escape(item.shortVersion))</title>
            \(linkLine)      <sparkle:version>\(escape(item.version.rawValue))</sparkle:version>
                  <sparkle:shortVersionString>\(escape(item.shortVersion))</sparkle:shortVersionString>
            \(minOSLine)      <enclosure url="\(escape(localEnclosureURL.absoluteString))" sparkle:edSignature="\(escape(item.edSignature))" length="\(fileSize)" type="application/octet-stream"/>
                </item>
              </channel>
            </rss>
            """
        return Data(xml.utf8)
    }
}

private final class AppcastXMLParserDelegate: NSObject, XMLParserDelegate {
    var items: [AppcastItem] = []
    var failed = false

    private var insideItem = false
    private var deltasDepth = 0
    private var currentElement = ""
    private var textBuffer = ""

    private var versionString: String?
    private var shortVersionString: String?
    private var minimumSystemVersion: String?
    private var maximumSystemVersion: String?
    private var minimumUpdateVersion: String?
    private var hardwareRequirements: Set<String> = []
    private var channel: String?
    private var operatingSystem: String?
    private var enclosureURL: URL?
    private var edSignature: String?
    private var length: UInt64?
    private var isInformationOnly = false
    private var releaseNotesHTML: String?
    private var releaseURL: URL?

    func parser(
        _ parser: XMLParser,
        didStartElement elementName: String,
        namespaceURI: String?,
        qualifiedName qName: String?,
        attributes attributeDict: [String: String] = [:]
    ) {
        let name = elementName.lowercased()
        if name == "item" {
            insideItem = true
            deltasDepth = 0
            resetItem()
            return
        }
        guard insideItem else { return }
        if name == "sparkle:deltas" {
            deltasDepth += 1
            return
        }
        guard deltasDepth == 0 else { return }

        currentElement = name
        textBuffer = ""

        if name == "sparkle:informationalupdate" {
            isInformationOnly = true
        } else if name == "enclosure" {
            if let rawURL = attributeDict["url"]?.trimmingCharacters(in: .whitespacesAndNewlines),
                let parsedURL = URL(string: rawURL)
            {
                enclosureURL = parsedURL
            }
            if let sig = attributeDict["sparkle:edSignature"]?.trimmingCharacters(in: .whitespacesAndNewlines), !sig.isEmpty {
                edSignature = sig
            }
            if let lenText = attributeDict["length"]?.trimmingCharacters(in: .whitespacesAndNewlines),
                let parsedLength = UInt64(lenText)
            {
                length = parsedLength
            }
            if let attrVersion = attributeDict["sparkle:version"]?.trimmingCharacters(in: .whitespacesAndNewlines),
                !attrVersion.isEmpty, versionString == nil
            {
                versionString = attrVersion
            }
            if let attrShort = attributeDict["sparkle:shortVersionString"]?.trimmingCharacters(in: .whitespacesAndNewlines),
                !attrShort.isEmpty, shortVersionString == nil
            {
                shortVersionString = attrShort
            }
            if let os = attributeDict["sparkle:os"]?.trimmingCharacters(in: .whitespacesAndNewlines), !os.isEmpty {
                operatingSystem = os
            }
        }
    }

    func parser(_ parser: XMLParser, foundCharacters string: String) {
        guard insideItem, deltasDepth == 0 else { return }
        textBuffer += string
    }

    func parser(_ parser: XMLParser, foundCDATA cdataBlock: Data) {
        guard insideItem, deltasDepth == 0, let text = String(data: cdataBlock, encoding: .utf8) else { return }
        textBuffer += text
    }

    func parser(_ parser: XMLParser, didEndElement elementName: String, namespaceURI: String?, qualifiedName qName: String?) {
        let name = elementName.lowercased()
        if name == "item" {
            commitItem()
            insideItem = false
            return
        }
        guard insideItem else { return }
        if name == "sparkle:deltas" {
            deltasDepth = max(0, deltasDepth - 1)
            return
        }
        guard deltasDepth == 0 else { return }

        let trimmed = textBuffer.trimmingCharacters(in: .whitespacesAndNewlines)
        switch name {
        case "sparkle:version":
            if !trimmed.isEmpty { versionString = trimmed }
        case "sparkle:shortversionstring":
            if !trimmed.isEmpty { shortVersionString = trimmed }
        case "sparkle:minimumsystemversion":
            if !trimmed.isEmpty { minimumSystemVersion = trimmed }
        case "sparkle:maximumsystemversion":
            if !trimmed.isEmpty { maximumSystemVersion = trimmed }
        case "sparkle:minimumupdateversion":
            if !trimmed.isEmpty { minimumUpdateVersion = trimmed }
        case "sparkle:hardwarerequirements":
            for req in trimmed.split(separator: ",") {
                let value = req.trimmingCharacters(in: .whitespacesAndNewlines).lowercased()
                if !value.isEmpty { hardwareRequirements.insert(value) }
            }
        case "sparkle:channel":
            if !trimmed.isEmpty { channel = trimmed }
        case "description":
            if !trimmed.isEmpty { releaseNotesHTML = trimmed }
        case "link":
            if let url = URL(string: trimmed) { releaseURL = url }
        default:
            break
        }
        currentElement = ""
        textBuffer = ""
    }

    func parser(_ parser: XMLParser, parseErrorOccurred parseError: Error) {
        failed = true
    }

    private func resetItem() {
        currentElement = ""
        textBuffer = ""
        versionString = nil
        shortVersionString = nil
        minimumSystemVersion = nil
        maximumSystemVersion = nil
        minimumUpdateVersion = nil
        hardwareRequirements = []
        channel = nil
        operatingSystem = nil
        enclosureURL = nil
        edSignature = nil
        length = nil
        isInformationOnly = false
        releaseNotesHTML = nil
        releaseURL = nil
    }

    private func commitItem() {
        guard let rawVersion = versionString,
            let parsedVersion = UpdateVersion(rawVersion),
            let enclosureURL,
            let edSignature
        else {
            return
        }
        let item = AppcastItem(
            version: parsedVersion,
            shortVersion: shortVersionString ?? rawVersion,
            enclosureURL: enclosureURL,
            edSignature: edSignature,
            length: length,
            minimumSystemVersion: minimumSystemVersion.flatMap(UpdateVersion.init),
            maximumSystemVersion: maximumSystemVersion.flatMap(UpdateVersion.init),
            minimumUpdateVersion: minimumUpdateVersion.flatMap(UpdateVersion.init),
            hardwareRequirements: hardwareRequirements,
            channel: channel,
            operatingSystem: operatingSystem,
            isInformationOnly: isInformationOnly,
            releaseNotesHTML: releaseNotesHTML,
            releaseURL: releaseURL
        )
        items.append(item)
    }
}

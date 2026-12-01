// SPDX-License-Identifier: GPL-3.0-only

import CryptoKit
import Foundation

/// Verifies Sparkle EdDSA (Ed25519) signatures against the public key embedded in `Info.plist`.
public struct UpdateSignatureVerifier: Sendable {
    private let publicKey: Curve25519.Signing.PublicKey

    public init?(base64PublicKey: String) {
        let trimmed = base64PublicKey.trimmingCharacters(in: .whitespacesAndNewlines)
        guard let keyData = Data(base64Encoded: trimmed),
            let key = try? Curve25519.Signing.PublicKey(rawRepresentation: keyData)
        else {
            return nil
        }
        self.publicKey = key
    }

    public func isValid(base64Signature: String, for data: Data) -> Bool {
        let trimmed = base64Signature.trimmingCharacters(in: .whitespacesAndNewlines)
        guard let signature = Data(base64Encoded: trimmed), signature.count == 64 else {
            return false
        }
        return publicKey.isValidSignature(signature, for: data)
    }

    public func isValid(base64Signature: String, forFileAt url: URL) -> Bool {
        guard let data = try? Data(contentsOf: url, options: [.mappedIfSafe]) else {
            return false
        }
        return isValid(base64Signature: base64Signature, for: data)
    }
}

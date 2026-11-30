// SPDX-License-Identifier: GPL-3.0-only

import Foundation
import Testing

@testable import KeyfariCore

@Suite struct ProductCatalogTests {
    @Test func theSiblingsAreEveryProjectButThisOne() {
        #expect(ProductCatalog.own.name == "Keyfari")
        #expect(ProductCatalog.all.contains(ProductCatalog.own))
        #expect(ProductCatalog.siblings.map(\.name) == ["Doorman", "GitDiff", "weread2notion-AI"])
    }

    @Test func everyAddressIsAGitHubPageOfTheAuthor() {
        let addresses = ProductCatalog.all.map(\.repository)
        #expect(Set(addresses).count == ProductCatalog.all.count)
        for product in ProductCatalog.all {
            #expect(product.repository.hasPrefix(ProductCatalog.authorProfile + "/"), "\(product.name) is not under the author's profile")
            #expect(product.repositoryURL?.scheme == "https")
            #expect(product.repositoryURL?.host == "github.com")
        }
        #expect(ProductCatalog.own.repository == "https://github.com/hodgekou/keyfari")
        #expect(ProductCatalog.authorProfileURL?.absoluteString == "https://github.com/hodgekou")
        #expect(ProductCatalog.authorProfile.hasSuffix("/" + ProductCatalog.author))
    }

    @Test func everyTaglineIsTranslated() {
        for product in ProductCatalog.all {
            #expect(!product.tagline.isEmpty)
            #expect(Localizer.table[product.tagline] != nil, "\(product.name) has no translated tagline")
        }
    }
}

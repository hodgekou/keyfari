# Keyfari

[English](README.md) · [简体中文](README.zh-CN.md) · **日本語**

> **マウスの代わりに、キーボードを。**

キーボードで Mac や Windows PC を操作できます。Mac では **⌘⇧Space（Command + Shift + スペース）**、Windows では **Ctrl+Shift+Space（Ctrl + Shift + スペース）** を押すと、すべてのディスプレイでボタンやリンク、メニュー項目の横に英字のラベルが表示されます。その文字を入力すると、対応する項目をクリックできます。

Keyfari は **macOS** と **Windows** に対応しています：[macOS にインストール](#macos) · [Windows にインストール](#windows)（プレビュー版）

Keyfari は Vimac や Homerow の代わりに使える、無料のオープンソースアプリです。名前でボタンを探す、ページをスクロールする、Mission Control でウインドウを選ぶといった操作にも対応しています。「画面収録」を許可すると、画像内の文字やアプリが公開していないアイコンにもラベルが付きます。

| 「プレビュー」での通常のラベル表示 | 「画面収録」を許可した場合 |
| --- | --- |
| ![「プレビュー」のツールバーに付いたラベル](docs/images/hints-without-text-detection.png) | ![画像の文字にも付いたラベル](docs/images/hints-with-text-detection.png) |

## インストール

### macOS

Apple シリコン搭載の Mac で、**macOS 14 Sonoma 以降**が必要です。

Intel プロセッサ搭載の Mac に対応する最後のバージョンは 0.6.1 です。[リリースページ](https://github.com/hodgekou/keyfari/releases/tag/v0.6.1)からダウンロードするか、次のコマンドでインストールします。

```sh
curl -fsSL https://raw.githubusercontent.com/hodgekou/keyfari/main/install.sh | bash -s -- --version v0.6.1
```

**コマンドひとつでインストール（推奨）**

ターミナルに次のコマンドを貼り付け、Return キーを押します。

```sh
curl -fsSL https://raw.githubusercontent.com/hodgekou/keyfari/main/install.sh | bash
```

インストーラは最新の macOS リリースを取得し、SHA-256 チェックサムとアプリのコード署名を検証したうえで、実行中の Keyfari を正常終了し、設定を保ったまま旧環境から移行して「アプリケーション」にインストールして開きます。更新するときも同じコマンドを実行できます。`--version vX.Y.Z` で特定バージョンを指定したり、`--uninstall`（`--purge` で設定も削除）でアンインストールしたりできます。

**直接ダウンロードする場合** — [最新リリース](https://github.com/hodgekou/keyfari/releases/latest)の **Assets** から `.dmg` ファイルをダウンロードします。ファイルを開き、**Keyfari** を「アプリケーション」フォルダにドラッグします。

### Windows

Windows 版はプレビュー版です。x64 と arm64 の Windows 10 22H2 と Windows 11 に対応しています。macOS 版とは別に開発しており、バージョン番号も別です。

1. [リリースページ](https://github.com/hodgekou/keyfari/releases)で、**Keyfari for Windows** というタイトルの最新リリースを探します。**Pre-release** と表示されています。
2. **Assets** から `Keyfari-win-x64-Setup.exe` をダウンロードします。Snapdragon など Arm プロセッサ搭載の PC では `Keyfari-win-arm64-Setup.exe` をダウンロードします。
3. ダウンロードしたファイルを実行します。管理者権限は不要です。

インストーラーにはコード署名がないため、初回は Microsoft Defender SmartScreen が「Windows によって PC が保護されました」と表示して止め、発行元は「不明な発行元」と表示されます。これは Windows がこのファイルをまだ知らないというだけです。「詳細情報」を選んでから「実行」を選ぶと、インストールを続けられます。

ショートカットは macOS 版と同じで、⌘ の代わりに Ctrl を使います。初回起動、ショートカット、既知の制限は [Windows 版の README](windows/README.md)（英語）をご覧ください。このページの残りの部分は macOS 版の説明です。

## 初回起動

上記のコマンドでインストールした場合は、手順 4 に進んでください。

ディスクイメージは Apple の Developer ID で署名されていないため、初回は macOS がブロックします。手順 1〜3 に従うか、ターミナルを使う場合は代わりに次のコマンドを一度実行してから Keyfari を開いてください。

```sh
xattr -dr com.apple.quarantine /Applications/Keyfari.app
```

1. 「アプリケーション」から Keyfari を開きます。macOS がアプリを検証できないという警告を表示したら、「完了」をクリックします。

   <img src="site/first-launch/not-opened.png" width="298" alt="Keyfari を開けないという macOS の警告。「ゴミ箱に入れる」と「完了」のボタンが表示されている">

   [GitHub Pages で初回起動の手順をスクリーンショット付きで見る](https://hodgekou.github.io/keyfari/#first-launch)

2. 「システム設定 → プライバシーとセキュリティ」の「セキュリティ」で Keyfari に関するメッセージを探し、「このまま開く」をクリックします。
3. もう一度、Keyfari を開くかどうかを確認する画面が表示されます。中央の **「このまま開く」** をクリックし、パスワードまたは Touch ID で認証してください。青いボタンは **「ゴミ箱に入れる」** です。クリックすると Keyfari がゴミ箱に移動するのでご注意ください。

   <img src="site/first-launch/confirm-open.png" width="298" alt="確認画面の中央にある「このまま開く」ボタンと、青い「ゴミ箱に入れる」ボタン">

4. ウェルカムガイドに従い、クリックやスクロールに必要な「アクセシビリティ」を許可します。画像内の文字やアイコンにもラベルを表示するには、「画面収録」も許可します。

## Finder で試す

Finder のウインドウを開き、**⌘⇧Space** を押してからキーを放します。フォルダの横に表示された文字を順番に入力すると、そのフォルダをクリックできます。**Esc** でキャンセルできます。

| 操作 | 初期ショートカット | 次の操作 |
| --- | --- | --- |
| クリック・右クリック | ⌘⇧Space | ラベルを入力します。最後の文字を Shift キーを押しながら入力すると右クリックになります。 |
| 名前で項目を検索 | ⌘⇧/ | 名前の一部を入力し、矢印キーで候補を選び、Return で確定します。 |
| スクロール | ⌘⇧J | J で下へ、K で上へスクロールします。Esc で終了します。 |
| ウインドウを選択 | Mission Control で ⌘⇧Space | 選びたいウインドウのラベルを入力します。 |

## 設定とアップデート

メニューバーの Keyfari アイコンから設定を開くと、ショートカットやラベルの外観を変更したり、設定と記憶済みのラベルを書き出したりできます。アイコンを非表示にしている場合は、「アプリケーション」から Keyfari をもう一度開いてください。

![設定画面でのラベルのプレビュー](docs/images/settings.png)

Keyfari は毎日バックグラウンドでアップデートを確認し、対応する最新の完全版を事前にダウンロードしてプロジェクトの EdDSA 署名で検証します。インストールと再起動は確認後にのみ行われ、インストール前に再確認してキャッシュが古ければ新しい版をバックグラウンドで準備し直し、オフライン時はキャッシュを保持して後日の再試行を案内します。手動で確認するにはメニューの「アップデートを確認…」を選び、自動確認は設定で無効にできます。バージョン 0.3.0 以前からアップデートする場合、「アクセシビリティ」と「画面収録」の許可を再度求められることがあります。

## プライバシー

文字認識は Mac 上で実行され、スクリーンショットはメモリ内にのみ保持されます。設定、記憶済みのラベル、任意の利用統計も Mac 内に保存されます。ネットワーク接続はアップデートの確認とダウンロードにのみ使用します。自動確認は設定で無効にできます。

## 開発に参加する

ローカルでのビルドや変更の提出については、[コントリビューションガイド](CONTRIBUTING.md)をご覧ください。不具合は [GitHub Issues](https://github.com/hodgekou/keyfari/issues) へお寄せください。セキュリティ上の問題の報告手順は[セキュリティポリシー](SECURITY.md)に記載されています。

## hodgekou のほかのプロジェクト

Keyfari は、同じ作者によるオープンソースプロジェクトのひとつです。

- [Doorman](https://github.com/hodgekou/doorman)：席を離れると、Mac が自動でロックされます。
- [GitDiff](https://github.com/hodgekou/gitdiff)：macOS と Windows 向けの軽量なデスクトップ Git クライアント。
- [weread2notion-AI](https://github.com/hodgekou/weread2notion-AI)：WeRead(微信読書)の本棚、ハイライト、メモを Notion に同期します。

[hodgekou のすべてのプロジェクト](https://github.com/hodgekou)

[公式サイト](https://hodgekou.github.io/keyfari/) · [変更履歴](CHANGELOG.md) · [GPL-3.0 ライセンス](LICENSE)

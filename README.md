# aoym ytdl

YouTube の動画を MP4 または MP3 で保存する、クラシックな Windows アプリです。

## 初回セットアップ

1. [GitHub Releases](https://github.com/ao81/aoym-ytdl/releases/latest) から Windows x64 用 ZIP をダウンロードして展開します。
2. `aoym-ytdl.exe` を起動し、「ツールを導入」を押します。WinGet が yt-dlp、FFmpeg、Deno をインストールします。セットアップが完了したらアプリに戻ります。

Windows 10 22H2 または Windows 11 の x64 版が対象です。WinGet は Microsoft Store の「アプリ インストーラー」に含まれます。手動でツールを用意する場合は、`yt-dlp.exe`、`ffmpeg.exe`、`ffprobe.exe`、`deno.exe` を exe と同じ場所の `tools` フォルダーに置くか、PATH に追加してください。

## 使い方

1. YouTube の動画、Shorts、配信アーカイブの URL を貼り付けます。
2. MP4 または MP3 を選びます。MP4 は画質の上限（240p〜2160p、または最高画質）と音質を指定できます。MP4 の音質にビットレートを指定すると AAC に変換します。MP3 は 96〜320 kbps から選べます。
3. 保存先を選び、「ダウンロード」を押します。保存先の初期値は Windows のダウンロードフォルダーです。同じ名前のファイルがある場合は末尾に連番を付けます。

ダウンロードは動画単位です。一覧の URL に動画 ID が含まれている場合は、その動画を保存します。画質は動画に用意されている候補から選ばれます。ビットレートを上げても元の音声の品質は上がりません。

自分が作成した動画など、ダウンロードする権利があるコンテンツに使用してください。YouTube 側の変更で取得できなくなった場合は、「ツールを導入」を再実行して yt-dlp を更新し、動作ログを確認してください。

## 開発とリリース

Windows と .NET 10 SDK が必要です。

```powershell
dotnet run --project src/AoymYtdl.csproj
dotnet run --project tests/AoymYtdl.Tests.csproj -c Release
```

GitHub Actions は `main` への push とプルリクエストでビルドとテストを実行します。`src/AoymYtdl.csproj` のバージョンと一致する `vX.Y.Z` タグを push すると、同じ検証を通過した Windows x64 用 ZIP と SHA-256 が GitHub Releases に公開されます。

すでに push 済みのタグを公開する場合は、Actions の **Build and release → Run workflow** で既存のタグを指定します。

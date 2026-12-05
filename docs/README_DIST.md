# Doll Blueprint Atelier（球体関節人形の設計図・型紙ツール）

球体関節人形（BJD）を石粉粘土などで原型制作するための、設計図（正面図・側面図）を作り、型紙を等倍の PDF で印刷する Windows 用のアプリです。通信はしません。

このファイルは、リリースの zip に入れる利用者向けの説明です。ソースコード・ビルド方法・仕様は GitHub の [リポジトリ](https://github.com/warabimochi-succubus-atelier/doll-blueprint-atelier) にあります。

> **English**: Doll Blueprint Atelier designs front and side blueprints of ball-jointed dolls and prints actual-size templates of each part (PDF / SVG). Unzip and run `DollBlueprintAtelier.exe`. No .NET install is needed (Windows 10 / 11, 64-bit). If SmartScreen warns you, choose *More info* → *Run anyway*. Print the PDF at *Actual size* and check the 10 cm scale with a ruler. The manual (`USER_MANUAL.md`) is in Japanese.

---

## zip の中身

| ファイル | 内容 |
|---|---|
| `DollBlueprintAtelier.exe` | アプリ本体 |
| `README.md` | このファイル |
| [`USER_MANUAL.md`](USER_MANUAL.md) | 使い方の説明書 |
| [`LICENSE`](LICENSE)・[`NOTICE.md`](NOTICE.md) | ライセンスと、ロゴ・アイコンの権利について |

## 動作環境

- Windows 10 / 11（64 bit 版）
- .NET などの追加インストールは不要です（exe 1 つで動きます）

## 起動

1. zip を右クリック →「すべて展開」で好きな場所に展開します
2. 展開したフォルダーの `DollBlueprintAtelier.exe` をダブルクリックします

- 「Windows によって PC が保護されました」と表示されたら、「詳細情報」→「実行」を押してください（署名していないアプリのため表示されます）
- 新しい版に更新するときは、新しい zip を展開し直します。作業中のデータは exe とは別の場所（`%LOCALAPPDATA%\DollBlueprintAtelier`）に自動保存されているので、そのまま引き継がれます
- 使い方は [USER_MANUAL.md](USER_MANUAL.md) にあります。アプリの中では、ツールバーの「？」（または **F1** キー）で操作の一覧を、「ⓘ」（バージョン情報）からこのマニュアルや GitHub のページを開けます

## 使い方のあらまし

1. 右のパネルの「📐 設計」タブで全高（mm）と頭身を入れ、「骨組みを再生成」を押します
2. 図の上の点（輪郭の制御点・基準線・関節）をドラッグして、各パーツ（頭・胸・腰・上腕・前腕・手・太もも・すね・足）の形を整えます
3. 「💾 保存」で設計データ（`*.blueprint.json`）に保存します
4. 「🖨 印刷」タブでパーツを選び、「📄 PDF を出力…」で型紙を保存して印刷します

紙の下書きの写真を背景に敷いて清書することもできます。詳しくは [USER_MANUAL.md](USER_MANUAL.md) を見てください。

## 印刷するときの注意

- PDF を Adobe Acrobat Reader などで開き、印刷ダイアログで必ず **「実際のサイズ」／「100%」** を選んでください（「用紙に合わせる」は不可）
- 印刷後、紙面の **10 cm 校正スケール**（下と左）を定規で測り、ずれていないか確認してください
- 用紙に収まらないときは複数ページに分かれます。「この線で切る」で切り、隣のページののりしろに重ねて、十字のマークを合わせて貼ってください
- 左右のあるパーツは左側だけを出力します。反対側は型紙を裏返して使ってください

## 不具合の報告・最新版

- 最新版: <https://github.com/warabimochi-succubus-atelier/doll-blueprint-atelier/releases>
- 不具合の報告・要望: <https://github.com/warabimochi-succubus-atelier/doll-blueprint-atelier/issues>

## ライセンス

[MIT License](LICENSE) のもとで公開しています。ただし、ロゴとアイコンは対象外です。詳しくは [NOTICE.md](NOTICE.md) を参照してください。

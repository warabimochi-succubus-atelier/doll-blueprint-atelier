# Doll Blueprint Atelier（球体関節人形の設計図・型紙ツール）

球体関節人形（BJD）を石粉粘土などで原型制作するための、設計図（正面図・側面図）を作り、型紙と断面ゲージを等倍の PDF で印刷する Windows 用のアプリです。通信はしません。

このファイルは、リリースの zip に入れる利用者向けの説明です。ソースコード・ビルド方法・仕様は GitHub のリポジトリにあります。

> **English**: Doll Blueprint Atelier designs front and side blueprints of ball-jointed dolls and prints actual-size templates and cross-section gauges (PDF). Unzip and run `DollBlueprintAtelier.exe`. No .NET install is needed (Windows 10 / 11, 64-bit). If SmartScreen warns you, choose *More info* → *Run anyway*. Print the PDF at *Actual size* and check the 10 cm scale with a ruler.

---

## zip の中身

| ファイル | 内容 |
|---|---|
| `DollBlueprintAtelier.exe` | アプリ本体 |
| `README.md` | このファイル |

## 動作環境

- Windows 10 / 11（64 bit 版）
- .NET などの追加インストールは不要です（exe 1 つで動きます）

## 起動

1. zip を右クリック →「すべて展開」で好きな場所に展開します
2. 展開したフォルダーの `DollBlueprintAtelier.exe` をダブルクリックします

- 「Windows によって PC が保護されました」と表示されたら、「詳細情報」→「実行」を押してください（署名していないアプリのため表示されます）
- 新しい版に更新するときは、新しい zip を展開し直します。作業中のデータは exe とは別の場所（`%LOCALAPPDATA%\DollBlueprintAtelier`）に自動保存されているので、そのまま引き継がれます

## 使い方（今の版は太ももだけ）

1. 左のパネルでスケール（1/3・1/4・1/6・任意の全高）と頭身を選び、「骨組みを再生成」を押します
2. 青い丸（輪郭の制御点）をドラッグして太ももの形を整えます。基準線（左端の三角）、関節の中心（四角）と直径（小さい丸）、断面の高さ（緑の四角）も動かせます。選んだものは左のパネルで数値（mm）でも入力できます
3. 「PDF を出力…」で型紙（正面・側面）と断面ゲージを保存します
4. 設計は「保存」で `*.blueprint.json` に保存し、「開く…」で読み込めます

操作：右（中）ドラッグで表示を移動、ホイールで拡大・縮小、Ctrl+Z / Ctrl+Y で元に戻す / やり直し。

## 印刷するときの注意

- PDF を Adobe Acrobat Reader などで開き、印刷ダイアログで必ず **「実際のサイズ」／「100%」** を選んでください（「用紙に合わせる」は不可）
- 印刷後、紙面の **10 cm 校正スケール**（下と左）を定規で測り、ずれていないか確認してください
- 用紙に収まらないときは複数ページに分かれます。「この線で切る」で切り、隣のページののりしろに重ねて、十字のマークを合わせて貼ってください
- 断面ゲージは楕円で近似した形です。実際の断面とは異なります
- 左右のあるパーツは左側だけを出力します。反対側は型紙を裏返して使ってください

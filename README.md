# Doll Blueprint Atelier (球体関節人形の設計図・型紙ツール)

![Doll Blueprint Atelier のデスクトップ版。左に正面図と側面図（下に足裏の図）、右に「パーツの表示と編集」のパネルが並ぶ画面](docs/images/screenshot-desktop.png)

## Overview (English)

**Doll Blueprint Atelier** is a Windows desktop app (WPF / .NET 10) for designing the front and side blueprints of a ball-jointed doll (BJD) and printing actual-size templates of each part, for sculpting the original by hand in stone clay or similar materials.

- **Made for paper and clay**: the goal is templates you can print and hold against the clay, not a pretty picture on screen. It works fully offline.
- **From height and head count**: enter the total height (50–2000 mm) and the number of heads tall (2–10), and the app builds landmarks, joints and outlines for the head, chest, pelvis, upper arm, forearm, hand, thigh, shin and foot. Shape them by dragging spline control points, or type values in millimetres.
- **Linked views**: the front and side views share the same height landmarks, so moving one updates both. The chest and pelvis are symmetric; hands and feet have five fingers / toes and a sole view. Guides for the eyes, brows, ears, jaw line, mouth and nose are printed on the head template.
- **From a paper sketch**: load a photo of a hand-drawn sketch (even one taken at an angle with a phone), click the four corners of the paper, and it becomes an actual-size underlay to trace over.
- **Actual-size output**: export PDF or SVG templates (A4, A3 or Letter) with a 10 cm calibration scale and a grid. Parts that do not fit are split over several pages with glue margins and alignment marks.

### Basic workflow

1. In the *設計* (Design) tab, enter the total height and heads tall, and press *骨組みを再生成* (Regenerate skeleton).
2. Drag the outline points, landmarks and joints to shape each part. Press a number key (1–9) to focus on one part, 0 for the whole doll.
3. **💾 Save** the design as `*.blueprint.json`. Work in progress is also saved automatically.
4. In the *印刷* (Print) tab, pick the parts and the paper, press **📄 PDF を出力…** (Export PDF), and print it at **actual size (100%)**. Check the 10 cm scale with a ruler.

3D modelling and general drawing tools are out of scope. The user interface is in Japanese.

### Get the app

- **Windows desktop app**: open the [Releases page](https://github.com/warabimochi-succubus-atelier/doll-blueprint-atelier/releases), download `DollBlueprintAtelier-vX.Y.Z-win-x64.zip` from *Assets* of the newest release, unzip it, and run `DollBlueprintAtelier.exe`. No .NET install is needed (Windows 10 / 11, 64-bit). If Windows SmartScreen warns you, choose *More info* → *Run anyway*. See [USER_MANUAL.md](USER_MANUAL.md) for the full manual and [docs/SPEC.md](docs/SPEC.md) for the specification (both in Japanese).

---

## 概要

球体関節人形（BJD）を石粉粘土などで手作業で原型制作するための、**設計図（正面図・側面図）を作り、型紙として等倍で印刷する**ツールです。

- 画面で綺麗に描くことより、**紙に出して粘土に当てて使える**ことを優先します
- 全高と頭身から骨組みを生成し、スプラインの制御点で輪郭を調整します
- 高さの基準線を正面図と側面図で共有し、両方の図が連動します
- パーツ別の型紙を等倍の PDF で出力します（10cm 校正スケール・方眼付き）

3D モデリングや汎用のお絵描き機能は扱いません。

> 趣味のドールカスタマー活動「わらびもちサキュバス工房」のために作っています。

## 状態

頭、胴体（**胸・腰**）、腕（**上腕・前腕・手**）、脚（**太もも・すね・足**）を実装しています。仕様は [docs/SPEC.md](docs/SPEC.md) を参照してください。

- 全高（mm）と頭身から、基準線・関節・胴体と脚の輪郭の初期値を生成（胴体は左右対称で、右半分を編集）
- 正面図と側面図を高さをそろえて並べ、制御点・基準線・関節をドラッグか数値で調整（正面は左右対称表示）
- パーツごと（またはすべて）の型紙（正面・側面）を等倍の PDF / SVG で出力
- 設計データを JSON で保存・読み込み、作業中のデータは自動保存
- 紙の下書き（スマホで斜めから撮った写真も可）を補正して背景に敷き、清書できる
- 足は側面図の足裏を土踏まずのある曲線にでき、足裏の形（裏から見た図、5 本の足の指つき）も作れる。足裏の長さは側面図、幅は正面図に合わせて伸び縮みする
- 側面図の手は手のひらの形（5 本の指つき）。足裏と同じく輪郭の点で形を作り、指も点を動かして曲げたり太くしたりする。高さは手首〜指先の基準線に合わせて伸び縮みする
- 輪郭の点は、四角で囲むか Ctrl／Shift＋クリックでまとめて選び、同時に動かせる
- 線の上をダブルクリックで点を足し、Delete で選んだ点を消せる
- 頭だけ・手だけなど、1 つのパーツに集中して編集できる（ほかは薄く表示してロックし、そのパーツに拡大）
- 図の上の表示バーで、基準線（名前・高さごと）や図の名前を出す・隠す、編集中のパーツに合わせて拡大する、画面を左右反転してバランスを確かめながら編集する、ができる。画面を 90° ずつ回せるので、手のひら・足裏も指先・つま先を上にして編集できる（左右反転とも組み合わせられる）
- 頭に仮の目（位置決め用の絵）、眉、耳、あごの線、口の当たりを置ける。側面図の鼻の頂点は正面図に印で出る。どれも頭の型紙に細い線で印刷される
- パーツごとに「表示」と「編集」を切り替えられる（胴と腕を表示したまま胴だけ動かす、など）

体の比率の初期値は、一般的な人体のプロポーションをもとにした独自の仮の値です（`DollBlueprintAtelier.Core/Proportions/ProportionTable.cs`）。実際に印刷して試した結果で調整していきます。

## 使い方

詳しい使い方は [USER_MANUAL.md](USER_MANUAL.md) にあります（リリースの zip にも入ります）。

1. アプリを起動し、右のパネルの「設計」タブで全高（mm）と頭身を入れて「骨組みを再生成」
2. 青い丸（輪郭の制御点）をドラッグして各パーツの形を整える（「パーツの表示と編集」で、編集しないパーツをロックしたり隠したりできる）。2 本指スワイプ（ホイール）か、スペース＋左ドラッグ（右ドラッグ・中ドラッグでも）で表示を移動、ピンチ（Ctrl＋ホイール）で拡大できる。基準線（左端の三角）や関節（四角）も動かせる。操作とショートカットの一覧はツールバーの「？」（F1）
3. 「印刷」でパーツを選び、「PDF を出力…」で型紙を保存して、下の注意に従って印刷する

紙の下書きから清書するときは、「下書きを読み込む…」で写真を選び、紙の四隅を 左上→右上→右下→左下 の順にクリックして紙の大きさ（A4 など）を選びます。斜めから撮った写真が真上から見た実寸の画像に直されます。そのあと「足裏に合わせる」などで位置を合わせ、制御点を下書きの線に合わせていきます。

## 技術構成

同じ工房の doll-iris-atelier（虹彩作成アプリ）と同じ構成です。

| プロジェクト | 内容 |
|---|---|
| `DollBlueprintAtelier.Core` | 設計データ、幾何計算、編集の処理、型紙のレイアウト、JSON、SVG（WPF に依存しない） |
| `DollBlueprintAtelier.Rendering` | 等倍の PDF 書き出し（WPF） |
| `DollBlueprintAtelier` | PC 版のデスクトップアプリ（WPF） |
| `DollBlueprintAtelier.Tests` | xUnit のテスト |
| `DollBlueprintAtelier.Web` | iPhone 向けの Web 版（Blazor WebAssembly、後で追加） |

- C#、.NET 10（Windows）。GPU 不要
- 内部単位はすべて mm、設計データは JSON（`*.blueprint.json`）で保存・読み込み

## 開発

.NET 10 SDK（Windows）が必要です。

```powershell
dotnet run --project DollBlueprintAtelier
```

```powershell
dotnet test DollBlueprintAtelier.Tests
```

テストを実行すると、確認用のサンプル（PDF・SVG・画面の画像）が `SampleOutputs/` に出力されます（Git 管理外）。

### リリース

`DollBlueprintAtelier/DollBlueprintAtelier.csproj` の `<Version>` と同じタグを push すると、GitHub Actions が .NET 不要の exe を作り、`DollBlueprintAtelier-<タグ>-win-x64.zip` を GitHub Release に添付します。`v0.2.0-beta` のように `-` の後に続きのあるタグはプレリリース、`v0.1.0` のような普通のタグは通常のリリース（Latest）になり、リリースノートは前のタグからのプルリクエストで作られます。タグと `<Version>` が一致しないときは失敗します。zip には exe と、利用者向けの [docs/README_DIST.md](docs/README_DIST.md)（`README.md` として）、[USER_MANUAL.md](USER_MANUAL.md)、[LICENSE](LICENSE)、[NOTICE.md](NOTICE.md) が入ります。文書はリポジトリと同じ配置にするので、文書の間のリンクは zip の中でもつながります（`DistributionDocsTests` で確かめています）。

```powershell
git tag v0.1.0
```

```powershell
git push origin v0.1.0
```

## 印刷するときの注意

- PDF を Adobe Acrobat Reader などで開き、印刷ダイアログで必ず **「実際のサイズ」／「100%」** を選んでください（「用紙に合わせる」は不可）
- 印刷後、紙面の **10cm 校正スケール** を定規で測り、ずれていないか確認してください

## 参考画像について

ネット上の設計図などの参考画像は他者の著作物のため、リポジトリには含めません。手元で使う場合は `references/` フォルダに置いてください（`.gitignore` で除外します）。

## ライセンス

[MIT License](LICENSE) のもとで公開しています。ただし、ロゴとアイコンは対象外です。詳しくは [NOTICE.md](NOTICE.md) を参照してください。

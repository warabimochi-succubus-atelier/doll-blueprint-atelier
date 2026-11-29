# Doll Blueprint Atelier

球体関節人形（BJD）を石粉粘土などで手作業で原型制作するための、**設計図（正面図・側面図）を作り、型紙として等倍で印刷する**ツールです。

- 画面で綺麗に描くことより、**紙に出して粘土に当てて使える**ことを優先します
- スケールと頭身から骨組みを生成し、スプラインの制御点で輪郭を調整します
- 高さの基準線を正面図と側面図で共有し、両方の図が連動します
- パーツ別の型紙と、楕円で近似した断面ゲージを等倍の PDF で出力します（10cm 校正スケール・方眼付き）

3D モデリングや汎用のお絵描き機能は扱いません。

> 趣味のドールカスタマー活動「わらびもちサキュバス工房」のために作っています。

## 状態

胴体（**胸・腰**）と脚（**太もも・すね・足**）を実装しています。仕様は [docs/SPEC.md](docs/SPEC.md) を参照してください。

- スケール（1/3・1/4・1/6・任意の全高）と頭身から、基準線・関節・胴体と脚の輪郭の初期値を生成（胴体は左右対称で、右半分を編集）
- 正面図と側面図を高さをそろえて並べ、制御点・基準線・関節をドラッグか数値で調整（正面は左右対称表示）
- パーツごと（またはすべて）の型紙（正面・側面）と、断面ゲージ（足以外、各 3 か所）を等倍の PDF / SVG で出力
- 設計データを JSON で保存・読み込み、作業中のデータは自動保存
- 紙の下書き（スマホで斜めから撮った写真も可）を補正して背景に敷き、清書できる
- 足は側面図の足裏を土踏まずのある曲線にでき、足裏の形（裏から見た図）も作れる。足裏の長さは側面図、幅は正面図に合わせて伸び縮みする

体の比率の初期値は、一般的な人体のプロポーションをもとにした独自の仮の値です（`DollBlueprintAtelier.Core/Proportions/ProportionTable.cs`）。実際に印刷して試した結果で調整していきます。

## 使い方

1. アプリを起動し、左のパネルでスケールと頭身を選んで「骨組みを再生成」
2. 青い丸（輪郭の制御点）をドラッグして胸・腰・太もも・すね・足の形を整える。2 本指スワイプ（ホイール）で表示を移動、ピンチ（Ctrl＋ホイール）で拡大できる。基準線（左端の三角）や関節（四角）も動かせる
3. 「印刷」でパーツを選び、「PDF を出力…」で型紙と断面ゲージを保存して、下の注意に従って印刷する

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

`DollBlueprintAtelier/DollBlueprintAtelier.csproj` の `<Version>` と同じタグを push すると、GitHub Actions が .NET 不要の exe を作り、`DollBlueprintAtelier-<タグ>-win-x64.zip` を GitHub Release に添付します（0.x はプレリリース）。zip には利用者向けの [docs/README_DIST.md](docs/README_DIST.md) が README.md として入ります。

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

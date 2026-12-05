using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace DollBlueprintAtelier;

/// <summary>
/// 「操作のしかた」: how to show and edit parts, move points and the view, and what each mark on the canvas means.
/// A window of its own instead of a section of the side panel: it is read while learning, not at every edit.
/// Each section is a table: the key or mouse action on the left (as a key cap), what it does on the right; the marks
/// are drawn as on the canvas (same shape and color, on white paper).
/// </summary>
public partial class HelpWindow : Window
{
    public HelpWindow()
    {
        InitializeComponent();
        KeyDown += (_, e) =>
        {
            if (e.Key is Key.Escape or Key.F1)
            {
                Close();
                e.Handled = true;
            }
        };

        Section("パーツの表示と編集", "右パネルの一覧。どれも画面だけで、設計や印刷には影響しません",
            Row(["表示"], "線を出す（外すと隠れる）"),
            Row(["編集"], "点を出して動かせるようにする（外すとロック）"),
            Row(["集中", "パーツ名をクリック"], "そのパーツだけ編集できるようにして拡大（ほかは薄く表示してロック）"),
            Row(["0"], "全体：すべて表示・編集できるようにして全体を表示"),
            Row(["1〜9"], "一覧の上から順に集中\n1 頭　2 胸　3 腰　4 上腕　5 前腕　6 手　7 太もも　8 すね　9 足"));

        Section("点を動かす", null,
            Row(["左ドラッグ"], "点・基準線・関節を動かす", "点の上で"),
            Row(["左ドラッグ"], "囲んだ点をまとめて選ぶ", "何もないところで"),
            Row(["Ctrl / Shift + クリック"], "点を選択に足す・はずす"),
            Row(["← ↑ → ↓"], "選んだ点を 1 mm ずつ動かす（Ctrl を押しながらで 0.1 mm）"),
            Row(["ダブルクリック"], "点を足す", "線の上で"),
            Row(["Delete"], "選んだ点を消す"),
            Row(["Esc"], "選択をやめる（ドラッグ中は動かした点・下書きを元の位置に戻す）"),
            Row(["右クリック"], "その点でできる操作のメニュー（あるとき）", "点の上で"),
            Row(["Shift + ドラッグ"], "下書きを動かす", "何もないところで"),
            Row(["Ctrl + Z"], "元に戻す"),
            Row(["Ctrl + Y"], "やり直し"));

        Section("画面の見かた", null,
            Row(["ホイール", "2 本指スワイプ"], "上下に動かす（Shift を押しながらで左右）"),
            Row(["Ctrl + ホイール", "ピンチ"], "カーソルの位置を中心に拡大・縮小"),
            Row(["Space + 左ドラッグ", "右ドラッグ", "中ドラッグ"], "画面を動かす"),
            Row(["Home"], "画面に合わせる（編集中のパーツが収まるように）"),
            Row(["左に回す", "右に回す"], "画面を 90° 回す（足裏は右に 1 回でつま先が上、手のひらは 2 回で指先が上）", "図の上のボタン"),
            Row(["F1"], "この説明を開く・閉じる"));

        Section("ファイル", null,
            Row(["Ctrl + S"], "保存"),
            Row(["Ctrl + O"], "開く"));

        var blue = Rgb(0x1E, 0x46, 0xA0);
        var orange = Rgb(0xBE, 0x6E, 0x28);
        var purple = Rgb(0x5A, 0x3C, 0x82);
        Section("点の形と色", "点はカーソルの近くに来ると現れます（図の上の「点をすべて表示」で全部）",
            Mark(Dot(9, Brushes.White, blue, 1.5), "輪郭の制御点（手・足裏は小さめ）"),
            Mark(Dot(9, Brushes.OrangeRed, blue, 1.5), "選んでいる点"),
            Mark(Dot(9, Brushes.SkyBlue, blue, 1.5), "カーソルがいちばん近い点（クリックでつかめる）"),
            Mark(new Rectangle { Width = 7, Height = 7, Fill = Brushes.White, Stroke = orange, StrokeThickness = 1.2 },
                "関節の中心（動かすと関節が移動）"),
            Mark(JointDiameter(orange), "関節の直径（正面図の円の右端。左右に動かす）"),
            Mark(new Polygon { Points = PointCollection.Parse("0,5 9,0 9,10"), Fill = Brushes.Gray }, "基準線（上下に動かす）"),
            Mark(new Polygon { Points = PointCollection.Parse("5,0 10,5 5,10 0,5"), Fill = Brushes.White, Stroke = purple, StrokeThickness = 1.5 },
                "目・口・耳・眉の位置"),
            Mark(Dot(6, purple, null, 0), "目・口・耳の大きさ、眉の長さ"),
            Mark(Dot(6, Brushes.White, purple, 1.3), "あごの線の点"));
    }

    private sealed record HelpRow(UIElement Left, string What);

    /// <summary>
    /// A row whose left side is key caps. Each entry of <paramref name="ways"/> is one way to do it (shown with ／
    /// between them); "Ctrl + Z" is shown as two caps joined by ＋. <paramref name="where"/> says where on the canvas,
    /// in small muted text under the caps.
    /// </summary>
    private static HelpRow Row(string[] ways, string what, string? where = null)
    {
        var caps = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
        for (int w = 0; w < ways.Length; w++)
        {
            if (w > 0) caps.Children.Add(Plain("／"));
            var keys = ways[w].Split(" + ");
            for (int k = 0; k < keys.Length; k++)
            {
                if (k > 0) caps.Children.Add(Plain("＋"));
                caps.Children.Add(new Border
                {
                    Background = Theme("BgLight"), BorderBrush = Theme("BorderDark"), BorderThickness = new Thickness(1, 1, 1, 2),
                    CornerRadius = new CornerRadius(4), Padding = new Thickness(7, 1, 7, 1), Margin = new Thickness(0, 2, 0, 2),
                    Child = new TextBlock { Text = keys[k], FontSize = 12, Foreground = Theme("TextAccent") },
                });
            }
        }
        if (where is null) return new HelpRow(caps, what);
        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        stack.Children.Add(caps);
        stack.Children.Add(new TextBlock { Text = where, FontSize = 11, Foreground = Theme("TextMuted"), Margin = new Thickness(1, 0, 0, 1) });
        return new HelpRow(stack, what);
    }

    private static TextBlock Plain(string text) => new()
    {
        Text = text, Foreground = Theme("TextMuted"), Margin = new Thickness(4, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center,
    };

    /// <summary>A row of the legend: the mark on a small piece of white paper, as on the canvas.</summary>
    private static HelpRow Mark(UIElement mark, string what)
    {
        if (mark is FrameworkElement fe)
        {
            fe.HorizontalAlignment = HorizontalAlignment.Center;
            fe.VerticalAlignment = VerticalAlignment.Center;
        }
        return new HelpRow(new Border
        {
            Background = Brushes.White, CornerRadius = new CornerRadius(3), Width = 30, Height = 20,
            HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 2, 0, 2), Child = mark,
        }, what);
    }

    /// <summary>A heading, an optional note under it, and the rows as a two-column table with a line between rows.</summary>
    private void Section(string title, string? note, params HelpRow[] rows)
    {
        Body.Children.Add(new TextBlock
        {
            Text = title, FontSize = 15, FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, Body.Children.Count == 0 ? 0 : 18, 0, 2),
        });
        if (note is not null)
            Body.Children.Add(new TextBlock { Text = note, FontSize = 11, Foreground = Theme("TextMuted"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 4) });

        var table = new Grid { Margin = new Thickness(0, 4, 0, 0) };
        table.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(190) });
        table.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        for (int i = 0; i < rows.Length; i++)
        {
            table.RowDefinitions.Add(new RowDefinition());
            var line = new Border
            {
                BorderBrush = Theme("BorderDark"), BorderThickness = new Thickness(0, i == 0 ? 1 : 0, 0, 1),
                Background = i % 2 == 1 ? new SolidColorBrush(Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF)) : Brushes.Transparent,
            };
            Grid.SetRow(line, i);
            Grid.SetColumnSpan(line, 2);
            table.Children.Add(line);

            var left = new Border { Padding = new Thickness(6, 3, 8, 3), Child = rows[i].Left };
            Grid.SetRow(left, i);
            table.Children.Add(left);

            var what = new TextBlock
            {
                Text = rows[i].What, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 5, 6, 5), LineHeight = 19,
            };
            Grid.SetRow(what, i);
            Grid.SetColumn(what, 1);
            table.Children.Add(what);
        }
        Body.Children.Add(table);
    }

    private static Ellipse Dot(double size, Brush fill, Brush? stroke, double thickness) =>
        new() { Width = size, Height = size, Fill = fill, Stroke = stroke, StrokeThickness = thickness };

    private static Canvas JointDiameter(Brush color)
    {
        var c = new Canvas { Width = 22, Height = 10 };
        c.Children.Add(new Path
        {
            Stroke = color, StrokeThickness = 1, Fill = color,
            Data = System.Windows.Media.Geometry.Parse("M 2,5 L 20,5 M 2,5 L 5,3 L 5,7 Z M 20,5 L 17,3 L 17,7 Z"),
        });
        var dot = new Ellipse { Width = 6, Height = 6, Fill = color };
        Canvas.SetLeft(dot, 8);
        Canvas.SetTop(dot, 2);
        c.Children.Add(dot);
        return c;
    }

    private static SolidColorBrush Rgb(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }

    private static Brush Theme(string key) => (Brush)Application.Current.FindResource(key);
}

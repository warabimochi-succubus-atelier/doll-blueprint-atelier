using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using DollBlueprintAtelier.Editing;
using DollBlueprintAtelier.Models;
using DollBlueprintAtelier.Parts;
using DollBlueprintAtelier.Proportions;
using DollBlueprintAtelier.Rendering;
using DollBlueprintAtelier.Services;
using DollBlueprintAtelier.Sheets;
using DollBlueprintAtelier.Underlays;
using Microsoft.Win32;

namespace DollBlueprintAtelier;

public partial class MainWindow : Window
{
    public static readonly RoutedCommand UndoCommand = new();
    public static readonly RoutedCommand RedoCommand = new();
    public static readonly RoutedCommand SaveCommand = new();
    public static readonly RoutedCommand OpenCommand = new();
    /// <summary>画面に合わせる: the view bar's button and Home, the view's most used operation next to moving points.</summary>
    public static readonly RoutedCommand FitCommand = new();
    /// <summary>操作のしかた: the toolbar's ？ and F1.</summary>
    public static readonly RoutedCommand HelpCommand = new();

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>Work in progress is kept here after every change and restored on the next start (SPEC 5).</summary>
    private static readonly string AutosavePath = System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DollBlueprintAtelier", "autosave" + BlueprintJson.FileExtension);

    /// <summary>
    /// Kept beside the autosave: which file the work belongs to and whether it had unsaved changes, so restored work
    /// is still asked about before 新規 / 開く / closing replace it, and 上書き保存 still goes to its file.
    /// </summary>
    private static readonly string AutosaveStatePath = System.IO.Path.Combine(
        System.IO.Path.GetDirectoryName(AutosavePath)!, "autosave.state.json");

    private sealed record AutosaveState(string? FilePath, bool Dirty);

    private readonly EditorSession _session;
    private string? _filePath;
    private bool _updatingUi;

    public MainWindow()
    {
        InitializeComponent();
        WindowSizeStore.Restore(this, PartsSection);
        ShowLogo();
        CommandBindings.Add(new CommandBinding(UndoCommand, (_, _) => Undo_Click(this, new RoutedEventArgs())));
        CommandBindings.Add(new CommandBinding(RedoCommand, (_, _) => Redo_Click(this, new RoutedEventArgs())));
        CommandBindings.Add(new CommandBinding(SaveCommand, (_, _) => Save(false)));
        CommandBindings.Add(new CommandBinding(OpenCommand, (_, _) => Open_Click(this, new RoutedEventArgs())));
        CommandBindings.Add(new CommandBinding(FitCommand, (_, _) => { FitView(); Canvas.Focus(); }));
        CommandBindings.Add(new CommandBinding(HelpCommand, (_, _) => ShowHelp()));
        SpacePanKey.Attach(this, Canvas, held => Canvas.PanKeyHeld = held);

        var restored = LoadAutosave(out var autosaveState, out string? autosaveNotice);
        _session = new EditorSession(restored ?? BlueprintGenerator.Create());
        if (restored is not null)
        {
            // An autosave from before the state was kept may hold unsaved work: treat it as unsaved
            _session.IsDirty = autosaveState?.Dirty ?? true;
            if (autosaveState?.FilePath is { } path && File.Exists(path)) _filePath = path;
            else if (autosaveState?.FilePath is not null) _session.IsDirty = true; // its file is gone: only the autosave has it
            if (_session.IsDirty) autosaveNotice ??= "前回の保存していない作業を戻しました。";
        }
        _session.Changed += (_, _) => RefreshPanel();
        Canvas.Session = _session;
        // One table, one row per part: name, 表示 (shown), 編集 (editable), 集中 (focus on it, D19).
        // Locking keeps the outline visible without handles; the focused row is lit.
        var header = new[] { "パーツ", "表示", "編集", "" };
        PartVisibilityPanel.RowDefinitions.Add(new RowDefinition());
        for (int c = 0; c < header.Length; c++)
        {
            var t = new TextBlock { Text = header[c], Foreground = ThemeBrush("TextMuted"), FontSize = 11, Margin = new Thickness(6, 0, 0, 4) };
            if (c is 1 or 2) t.Margin = new Thickness(0, 0, 0, 4);
            Grid.SetColumn(t, c);
            PartVisibilityPanel.Children.Add(t);
        }
        // First row: the whole doll. Its 集中 makes every part shown and editable and shows the whole; its 表示 and 編集
        // turn showing and editing on or off for every part at once.
        PartVisibilityPanel.RowDefinitions.Add(new RowDefinition());
        _wholeName = PartName("全体", WholeFocusTip, FocusAll);
        _wholeShown = new CheckBox { VerticalAlignment = VerticalAlignment.Center, ToolTip = "すべてのパーツの線をまとめて表示・非表示にします" };
        _wholeShown.Click += (_, _) =>
        {
            // On unless every part is already shown: then off
            bool allShown = _session.HiddenParts.Count == 0;
            foreach (var p in PartCatalog.All) _session.SetPartVisible(p.Id, !allShown);
            SyncPartBoxes();
        };
        _wholeEditable = new CheckBox { VerticalAlignment = VerticalAlignment.Center, ToolTip = "すべてのパーツの編集をまとめてオン・オフします" };
        _wholeFocus = new Button
        {
            Content = "集中", Padding = new Thickness(8, 1, 8, 1), Margin = new Thickness(0, 2, 2, 2), FontSize = 12,
            Style = (Style)FindResource("RowButton"),
            ToolTip = WholeFocusTip,
        };
        _wholeEditable.Click += (_, _) =>
        {
            // On unless every shown part is already editable: then off
            bool allEditable = PartCatalog.All.All(p => _session.HiddenParts.Contains(p.Id) || !_session.LockedParts.Contains(p.Id));
            foreach (var p in PartCatalog.All) _session.SetPartEditable(p.Id, !allEditable);
            SyncPartBoxes();
        };
        _wholeFocus.Click += (_, _) => FocusAll();
        foreach (var (el, col) in new (UIElement, int)[] { (_wholeName, 0), (_wholeShown, 1), (_wholeEditable, 2), (_wholeFocus, 3) })
        {
            Grid.SetRow(el, 1);
            Grid.SetColumn(el, col);
            PartVisibilityPanel.Children.Add(el);
        }
        int row = 2;
        foreach (var part in PartCatalog.All)
        {
            PartVisibilityPanel.RowDefinitions.Add(new RowDefinition());
            string id = part.Id;
            var p = part;
            string focusTip = $"{part.Name}だけを編集できるようにし、{part.Name}に拡大します（ほかのパーツは薄く表示してロック。キー {row - 1}）。\nあとから表示・編集のチェックを変えてもかまいません";
            var name = PartName(part.Name, focusTip, () => Focus(p));
            var shown = new CheckBox { IsChecked = true, VerticalAlignment = VerticalAlignment.Center, ToolTip = $"{part.Name}の線を表示します" };
            var editable = new CheckBox { IsChecked = true, VerticalAlignment = VerticalAlignment.Center, ToolTip = $"{part.Name}の点を出して動かせるようにします" };
            var focus = new Button
            {
                Content = "集中", Padding = new Thickness(8, 1, 8, 1), Margin = new Thickness(0, 2, 2, 2), FontSize = 12,
                Style = (Style)FindResource("RowButton"),
                ToolTip = focusTip,
            };
            shown.Click += (_, _) =>
            {
                _session.SetPartVisible(id, shown.IsChecked == true);
                SyncPartBoxes();
            };
            editable.Click += (_, _) =>
            {
                _session.SetPartEditable(id, editable.IsChecked == true);
                SyncPartBoxes();
            };
            focus.Click += (_, _) => Focus(p);
            _partRows[id] = (shown, editable);
            foreach (var (el, col) in new (UIElement, int)[] { (name, 0), (shown, 1), (editable, 2), (focus, 3) })
            {
                Grid.SetRow(el, row);
                Grid.SetColumn(el, col);
                PartVisibilityPanel.Children.Add(el);
            }
            row++;
        }
        Canvas.DragCompleted += (_, _) => Autosave();
        Canvas.Notice += (_, message) => StatusText.Text = message;
        Canvas.FitError += (_, message) =>
        {
            StatusText.Text = message;
            MessageBox.Show(this, message, "下書きを合わせられませんでした", MessageBoxButton.OK, MessageBoxImage.Information);
        };
        RefreshPanel();
        SyncPartBoxes();
        UpdateTitle();
        if (autosaveNotice is not null) StatusText.Text = autosaveNotice;
    }

    /// <summary>
    /// The work autosaved last time, or null. A broken autosave never blocks starting the app: it is set aside (renamed,
    /// not deleted) so the next autosave does not overwrite what may still be rescued, and <paramref name="notice"/> says where.
    /// </summary>
    private static Blueprint? LoadAutosave(out AutosaveState? state, out string? notice)
    {
        state = null;
        notice = null;
        if (!File.Exists(AutosavePath)) return null;
        Blueprint bp;
        try
        {
            bp = BlueprintJson.Deserialize(File.ReadAllText(AutosavePath));
        }
        catch (Exception)
        {
            try
            {
                string kept = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(AutosavePath)!,
                    $"autosave-broken-{DateTime.Now:yyyyMMdd-HHmmss}{BlueprintJson.FileExtension}");
                File.Move(AutosavePath, kept);
                notice = "前回の自動保存が読めなかったため、新しい設計で始めました。読めなかったファイルは残してあります: " + kept;
            }
            catch (Exception)
            {
                notice = "前回の自動保存が読めなかったため、新しい設計で始めました。";
            }
            return null;
        }
        try
        {
            if (File.Exists(AutosaveStatePath))
                state = System.Text.Json.JsonSerializer.Deserialize<AutosaveState>(File.ReadAllText(AutosaveStatePath));
        }
        catch (Exception)
        {
            state = null; // treated as unsaved work, the safe side
        }
        return bp;
    }

    private void Autosave()
    {
        try
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(AutosavePath)!);
            // Not waiting for the disk: this runs after every drag, and a broken autosave is set aside on the next start
            AtomicFile.WriteAllText(AutosavePath, BlueprintJson.Serialize(_session.Blueprint), flushToDisk: false);
            AtomicFile.WriteAllText(AutosaveStatePath,
                System.Text.Json.JsonSerializer.Serialize(new AutosaveState(_filePath, _session.IsDirty)), flushToDisk: false);
        }
        catch (Exception ex)
        {
            StatusText.Text = "自動保存に失敗しました: " + ex.Message;
        }
        UpdateTitle();
    }

    private void UpdateTitle()
    {
        string file = _filePath is null ? "未保存" : System.IO.Path.GetFileName(_filePath);
        Title = $"{_session.Blueprint.Meta.Name}（{file}{(_session.IsDirty ? " *" : "")}） - Doll Blueprint Atelier";
    }

    /// <summary>Puts the design values into the side panel and rebuilds the selection fields.</summary>
    private void RefreshPanel()
    {
        _updatingUi = true;
        var bp = _session.Blueprint;
        NameBox.Text = bp.Meta.Name;
        HeightBox.Text = bp.Params.TotalHeight.ToString("0.#", Inv);
        HeadsBox.Text = bp.Params.HeadsTall.ToString("0.##", Inv);
        SelectByTag(PaperBox, bp.Print.Paper.ToString());
        SelectByTag(OrientationBox, bp.Print.Orientation.ToString());
        _updatingUi = false;

        RefreshUnderlayPanel();
        SelectionTitle.Text = _session.SelectedTitle();
        // With nothing selected the title is only a hint: muted, so the panel's top does not call for attention
        bool nothingSelected = _session.Selection.Count == 0;
        SelectionTitle.Foreground = ThemeBrush(nothingSelected ? "TextMuted" : "TextAccent");
        SelectionTitle.FontWeight = nothingSelected ? FontWeights.Normal : FontWeights.SemiBold;
        // Rebuilt only when its fields change (another kind of item selected); while a point is dragged the panel is
        // told about every mouse move, and then only the numbers are updated
        var values = _session.SelectedValues();
        var actions = _session.SelectedActions();
        string key = string.Join("\u0001", values.Select(v => v.Label + "|" + v.Unit).Append("#").Concat(actions.Select(a => a.Label)));
        if (key == _selectionKey)
        {
            for (int i = 0; i < values.Count; i++) _selectionRows[i].Show(values[i]);
            for (int i = 0; i < actions.Count; i++) _selectionActions[i] = actions[i];
        }
        else
        {
            _selectionKey = key;
            _selectionRows.Clear();
            _selectionActions.Clear();
            SelectionFields.Children.Clear();
            foreach (var v in values)
                SelectionFields.Children.Add(ValueRow(v, "0.0", _selectionRows));
            for (int i = 0; i < actions.Count; i++)
            {
                int index = i;
                _selectionActions.Add(actions[i]);
                var button = new Button { Content = actions[i].Label, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 4, 0, 0) };
                button.Click += (_, _) => { _selectionActions[index].Run(); Autosave(); };
                SelectionFields.Children.Add(button);
            }
        }
        // Shown only while it has something to delete, so the selection box stays short
        DeletePointsButton.Visibility = _session.Selection.Any(Editing.EditorSession.Groupable) ? Visibility.Visible : Visibility.Collapsed;
        UndoButton.IsEnabled = _session.CanUndo;
        RedoButton.IsEnabled = _session.CanRedo;
        UpdateTitle();
    }

    private string? _selectionKey;
    private readonly List<ValueRowState> _selectionRows = new();
    private readonly List<EditorAction> _selectionActions = new();
    private string? _underlayKey;
    private readonly List<(ViewKind View, ValueRowState Row)> _underlayRows = new();

    /// <summary>
    /// Settings of each view's draft (SPEC 5.1). Rebuilt when a draft is added, removed, replaced (undo) or its
    /// display settings change; otherwise (e.g. while a draft is moved) only its numbers are updated.
    /// </summary>
    private void RefreshUnderlayPanel()
    {
        string key = string.Join(";", _session.Blueprint.Underlays.OrderBy(kv => kv.Key).Select(kv =>
            $"{kv.Key}:{System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(kv.Value)}:{kv.Value.ImageId}:{kv.Value.Visible}:" +
            $"{kv.Value.FlipX}:{kv.Value.Opacity.ToString(Inv)}:{kv.Value.IsRectified}:{_session.Blueprint.Images.ContainsKey(kv.Value.ImageId)}"));
        if (key == _underlayKey)
        {
            foreach (var view in _underlayRows.Select(r => r.View).Distinct().ToList())
            {
                var values = _session.UnderlayValues(view);
                var rows = _underlayRows.Where(r => r.View == view).Select(r => r.Row).ToList();
                for (int i = 0; i < rows.Count && i < values.Count; i++) rows[i].Show(values[i]);
            }
            return;
        }
        _underlayKey = key;
        _underlayRows.Clear();
        // Rebuilding while the user drags a slider would drop the drag; the opacity slider never triggers this
        UnderlayPanel.Children.Clear();
        foreach (var view in new[] { ViewKind.Front, ViewKind.Side })
        {
            if (!_session.Blueprint.Underlays.TryGetValue(view, out var u)) continue;
            string name = view == ViewKind.Front ? "正面" : "側面";
            var box = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
            _session.Blueprint.Images.TryGetValue(u.ImageId, out var image);
            box.Children.Add(new TextBlock
            {
                Text = $"{name}の下書き" + (image is null ? "" : $"：{image.FileName}") + (u.IsRectified ? "（補正済み・実寸）" : ""),
                FontWeight = FontWeights.SemiBold,
                TextWrapping = TextWrapping.Wrap,
            });

            var row = new WrapPanel();
            var visible = new CheckBox { Content = "表示", IsChecked = u.Visible, Margin = new Thickness(0, 2, 12, 2) };
            visible.Click += (_, _) => { _session.SetUnderlayDisplay(view, visible: visible.IsChecked == true); Autosave(); };
            var flip = new CheckBox { Content = "左右反転", IsChecked = u.FlipX, Margin = new Thickness(0, 2, 12, 2) };
            flip.Click += (_, _) => { _session.SetUnderlayDisplay(view, flipX: flip.IsChecked == true); Autosave(); };
            row.Children.Add(visible);
            row.Children.Add(flip);
            box.Children.Add(row);

            var opacityRow = new DockPanel();
            var label = new TextBlock { Text = "濃さ", Width = 36, VerticalAlignment = VerticalAlignment.Center };
            var slider = new Slider { Minimum = 0.05, Maximum = 1, Value = u.Opacity, IsMoveToPointEnabled = true };
            slider.ValueChanged += (_, e) =>
            {
                // Live preview without an undo step per tick
                u.Opacity = e.NewValue;
                _session.IsDirty = true;
                _session.Rebuild();
                Canvas.InvalidateVisual();
            };
            slider.PreviewMouseUp += (_, _) => Autosave();
            slider.PreviewKeyUp += (_, _) => Autosave(); // arrow keys, Home / End
            DockPanel.SetDock(label, Dock.Left);
            opacityRow.Children.Add(label);
            opacityRow.Children.Add(slider);
            box.Children.Add(opacityRow);

            box.Children.Add(new TextBlock { Text = "大きさと位置を合わせる（下書きの上をクリック）", Margin = new Thickness(0, 6, 0, 2), Foreground = ThemeBrush("TextSecondary") });
            var fitRow = new WrapPanel();
            fitRow.Children.Add(FitButton("足裏に合わせる", view, UnderlayFit.Sole));
            fitRow.Children.Add(FitButton("頭頂と足裏に合わせる", view, UnderlayFit.CrownAndSole));
            box.Children.Add(fitRow);

            var distRow = new WrapPanel();
            var dist = new TextBox { Text = "100", Width = 56, VerticalAlignment = VerticalAlignment.Center };
            distRow.Children.Add(dist);
            distRow.Children.Add(new TextBlock { Text = " mm の 2 点で", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 4, 0) });
            var distButton = new Button { Content = "合わせる" };
            distButton.Click += (_, _) =>
            {
                if (!TryParse(dist.Text, out double mm) || mm <= 0)
                {
                    MessageBox.Show(this, "長さを mm の数値で入力してください。", "2 点の距離で合わせる");
                    return;
                }
                _session.StartFit(view, UnderlayFit.Distance, mm);
                Canvas.Focus();
            };
            distRow.Children.Add(distButton);
            box.Children.Add(distRow);

            var underlayRows = new List<ValueRowState>();
            foreach (var v in _session.UnderlayValues(view)) box.Children.Add(ValueRow(v, "0.####", underlayRows));
            _underlayRows.AddRange(underlayRows.Select(r => (view, r)));

            var remove = new Button { Content = $"{name}の下書きを外す", HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 4, 0, 0) };
            remove.Click += (_, _) =>
            {
                // No confirmation: it can be undone, and the status bar says how
                _session.RemoveUnderlay(view);
                Autosave();
                StatusText.Text = $"{name}の下書きを外しました（元に戻す／Ctrl+Z で戻せます）。";
            };
            box.Children.Add(remove);
            UnderlayPanel.Children.Add(box);
        }
    }

    private Button FitButton(string text, ViewKind view, UnderlayFit fit)
    {
        var b = new Button { Content = text };
        b.Click += (_, _) =>
        {
            _session.StartFit(view, fit);
            Canvas.Focus();
        };
        return b;
    }

    private const string WholeFocusTip = "すべてのパーツを表示して編集できるようにし、全体を表示します（キー 0）";

    /// <summary>
    /// A part's name in the parts list. Clicking it is the same as its 集中: a wider target than the small button,
    /// for the list's most used action. The whole cell takes the click (transparent background), and the name lights
    /// up under the mouse so it reads as clickable.
    /// </summary>
    private TextBlock PartName(string text, string tip, Action focus)
    {
        var name = new TextBlock
        {
            Text = text, VerticalAlignment = VerticalAlignment.Stretch, Padding = new Thickness(6, 3, 0, 3),
            Background = System.Windows.Media.Brushes.Transparent, Cursor = Cursors.Hand, ToolTip = tip,
        };
        name.MouseEnter += (_, _) => name.Foreground = ThemeBrush("TextAccent");
        name.MouseLeave += (_, _) => name.ClearValue(TextBlock.ForegroundProperty);
        name.MouseLeftButtonUp += (_, e) => { focus(); e.Handled = true; };
        return name;
    }

    /// <summary>A color of the dark theme (App.xaml), for controls built in code.</summary>
    private static System.Windows.Media.Brush ThemeBrush(string key) => (System.Windows.Media.Brush)Application.Current.FindResource(key);

    /// <summary>The toolbar logo: the 64 px image of the app icon (an Image would pick its first, 16 px, frame).</summary>
    private void ShowLogo()
    {
        var decoder = System.Windows.Media.Imaging.BitmapDecoder.Create(
            new Uri("pack://application:,,,/Assets/AppIcon.ico"),
            System.Windows.Media.Imaging.BitmapCreateOptions.None, System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);
        LogoImage.Source = decoder.Frames.Where(f => f.PixelWidth >= 56).OrderBy(f => f.PixelWidth).FirstOrDefault()
            ?? decoder.Frames.OrderByDescending(f => f.PixelWidth).First();
    }

    private void About_Click(object sender, RoutedEventArgs e) => new AboutWindow { Owner = this }.ShowDialog();

    private HelpWindow? _help;

    /// <summary>
    /// Opens 操作のしかた beside the main window, not modal, so the canvas can be used with it open; when it is already
    /// open it comes to the front instead of opening a second one.
    /// </summary>
    private void ShowHelp()
    {
        if (_help is { IsLoaded: true })
        {
            if (_help.WindowState == WindowState.Minimized) _help.WindowState = WindowState.Normal;
            _help.Activate();
            return;
        }
        _help = new HelpWindow { Owner = this };
        _help.Closed += (_, _) => _help = null;
        // At the right of the main window, over the side panel, kept on the screens attached
        var topLeft = new Point(Left + ActualWidth - _help.Width - 24, Top + 80);
        if (WindowState == WindowState.Maximized) topLeft = new Point(SystemParameters.WorkArea.Right - _help.Width - 24, SystemParameters.WorkArea.Top + 80);
        _help.Left = Math.Max(SystemParameters.VirtualScreenLeft, topLeft.X);
        _help.Top = Math.Max(SystemParameters.VirtualScreenTop, topLeft.Y);
        // As tall as its text, but never past the bottom of the screen (it scrolls then)
        _help.MaxHeight = Math.Max(_help.MinHeight, SystemParameters.WorkArea.Bottom - _help.Top - 40);
        _help.Show();
    }

    /// <summary>A number box of the panel and the value it shows, which a refresh may point at a newer one.</summary>
    private sealed class ValueRowState(TextBox box, EditableValue value, string format)
    {
        public TextBox Box { get; } = box;
        public EditableValue Value { get; private set; } = value;

        public string Text => Value.Get().ToString(format, Inv);

        /// <summary>Shows <paramref name="value"/>; a box being typed in keeps what is typed until it is committed.</summary>
        public void Show(EditableValue value)
        {
            Value = value;
            if (!Box.IsKeyboardFocusWithin) Box.Text = Text;
        }
    }

    /// <summary>A labeled number box that commits on Enter or when it loses focus; its state goes to <paramref name="rows"/>.</summary>
    private DockPanel ValueRow(EditableValue v, string format, List<ValueRowState> rows)
    {
        var row = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
        var unit = new TextBlock { Text = v.Unit, Width = 44, Margin = new Thickness(4, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(unit, Dock.Right);
        var box = new TextBox { Text = v.Get().ToString(format, Inv), Width = 70 };
        DockPanel.SetDock(box, Dock.Right);
        var state = new ValueRowState(box, v, format);
        rows.Add(state);
        void Commit()
        {
            if (TryParse(box.Text, out double value) && Math.Abs(value - state.Value.Get()) > 1e-9)
            {
                state.Value.Set(value);
                Autosave();
            }
            // What was kept (a value may be held within its limits), also while the box still has the focus
            box.Text = state.Text;
        }
        box.KeyDown += (_, e) => { if (e.Key == Key.Enter) Commit(); };
        box.LostFocus += (_, _) => Commit();
        row.Children.Add(unit);
        row.Children.Add(box);
        row.Children.Add(new TextBlock { Text = v.Label, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center });
        return row;
    }

    private void ImportUnderlay_Click(object sender, RoutedEventArgs e)
    {
        var open = new OpenFileDialog { Filter = UnderlayImages.FileFilter, Title = "下書きの画像を選ぶ" };
        if (open.ShowDialog(this) != true) return;
        EmbeddedImage image;
        try
        {
            image = UnderlayImages.Load(open.FileName);
        }
        catch (Exception ex) when (ex is NotSupportedException or IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, ex.Message, "下書きを読み込めませんでした", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        var dlg = new UnderlayImportWindow(image) { Owner = this };
        if (dlg.ShowDialog() != true || dlg.Result is null) return;
        _session.ImportUnderlay(image, dlg.Result, dlg.Views);
        FitView();
        Autosave();
        StatusText.Text = dlg.Result.IsRectified
            ? "下書きを実寸で置きました。「足裏に合わせる」で位置を合わせてください。"
            : "下書きを置きました。「頭頂と足裏に合わせる」か「2 点で合わせる」で大きさを合わせてください。";
    }

    private static void SelectByTag(ComboBox box, string tag)
    {
        foreach (ComboBoxItem item in box.Items)
            if ((string)item.Tag == tag) { box.SelectedItem = item; return; }
    }

    private static string SelectedTag(ComboBox box) => (string)((ComboBoxItem)box.SelectedItem).Tag;

    private static bool TryParse(string text, out double value) => NumberInput.TryParse(text, out value);

    private void NameBox_LostFocus(object sender, RoutedEventArgs e)
    {
        string name = NameBox.Text.Trim();
        if (name.Length == 0 || name == _session.Blueprint.Meta.Name) return;
        _session.Blueprint.Meta.Name = name;
        _session.IsDirty = true;
        Autosave();
    }

    private void Regenerate_Click(object sender, RoutedEventArgs e)
    {
        if (!TryParse(HeightBox.Text, out double height) || height < BlueprintGenerator.MinTotalHeight || height > BlueprintGenerator.MaxTotalHeight)
        {
            MessageBox.Show(this, $"全高は {BlueprintGenerator.MinTotalHeight}〜{BlueprintGenerator.MaxTotalHeight} mm の数値で入力してください。", "骨組みを再生成");
            return;
        }
        if (!TryParse(HeadsBox.Text, out double heads) || heads < BlueprintGenerator.MinHeadsTall || heads > BlueprintGenerator.MaxHeadsTall)
        {
            MessageBox.Show(this, $"頭身は {BlueprintGenerator.MinHeadsTall}〜{BlueprintGenerator.MaxHeadsTall} の数値で入力してください。", "骨組みを再生成");
            return;
        }
        if (MessageBox.Show(this, "基準線・関節・輪郭を初期値で作り直します。手で調整した内容は消えます（元に戻すで取り消せます）。下書きはそのまま残ります。よろしいですか？",
                "骨組みを再生成", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK)
            return;

        var old = _session.Blueprint;
        var bp = BlueprintGenerator.Create(height, heads);
        bp.Meta = old.Meta;
        bp.Print = old.Print;
        // The drafts are what the new skeleton is fitted to: they stay
        bp.Underlays = old.Underlays;
        bp.Images = old.Images;
        _session.Replace(bp);
        _session.IsDirty = true;
        FitView();
        Autosave();
        StatusText.Text = "骨組みを再生成しました。";
    }

    private void PrintSettings_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_updatingUi || PaperBox.SelectedItem is null || OrientationBox.SelectedItem is null) return;
        _session.Blueprint.Print.Paper = Enum.Parse<PaperKind>(SelectedTag(PaperBox));
        _session.Blueprint.Print.Orientation = Enum.Parse<PaperOrientation>(SelectedTag(OrientationBox));
        _session.IsDirty = true;
        Autosave();
    }

    private bool ConfirmDiscard()
    {
        if (!_session.IsDirty) return true;
        var r = MessageBox.Show(this, "保存していない変更があります。保存しますか？", "Doll Blueprint Atelier",
            MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
        return r switch
        {
            MessageBoxResult.Yes => Save(false),
            MessageBoxResult.No => true,
            _ => false,
        };
    }

    private void New_Click(object sender, RoutedEventArgs e)
    {
        if (!ConfirmDiscard()) return;
        _filePath = null;
        _session.Replace(BlueprintGenerator.Create(), keepUndo: false);
        _session.IsDirty = false;
        FitView();
        Autosave();
    }

    private void Open_Click(object sender, RoutedEventArgs e)
    {
        if (!ConfirmDiscard()) return;
        var dlg = new OpenFileDialog { Filter = "設計データ (*.blueprint.json;*.json)|*.blueprint.json;*.json|すべてのファイル|*.*" };
        if (dlg.ShowDialog(this) != true) return;
        try
        {
            var bp = BlueprintJson.Deserialize(File.ReadAllText(dlg.FileName));
            _filePath = dlg.FileName;
            _session.Replace(bp, keepUndo: false);
            _session.IsDirty = false;
            FitView();
            Autosave();
            StatusText.Text = "開きました: " + dlg.FileName;
        }
        catch (Exception ex) when (ex is BlueprintFormatException or IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, ex.Message, "開けませんでした", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void Save_Click(object sender, RoutedEventArgs e) => Save(false);
    private void SaveAs_Click(object sender, RoutedEventArgs e) => Save(true);

    private bool Save(bool askPath)
    {
        string? path = _filePath;
        if (askPath || path is null)
        {
            var dlg = new SaveFileDialog
            {
                Filter = "設計データ (*.blueprint.json)|*.blueprint.json",
                FileName = SafeFileName(_session.Blueprint.Meta.Name) + BlueprintJson.FileExtension,
            };
            if (dlg.ShowDialog(this) != true) return false;
            path = dlg.FileName;
        }
        try
        {
            _session.PruneImages();
            _session.Blueprint.Meta.UpdatedAt = DateTimeOffset.Now;
            AtomicFile.WriteAllText(path, BlueprintJson.Serialize(_session.Blueprint));
            _filePath = path;
            _session.IsDirty = false;
            Autosave();
            StatusText.Text = "保存しました: " + path;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, ex.Message, "保存できませんでした", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
    }

    private static string SafeFileName(string name)
    {
        foreach (char c in System.IO.Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
        return name.Length == 0 ? "blueprint" : name;
    }

    /// <summary>The parts chosen for printing and a name for the file.</summary>
    private (IReadOnlyList<PartDefinition> Parts, string Name) SelectedParts()
    {
        string tag = SelectedTag(PartBox);
        return PartCatalog.Find(tag) is { } part
            ? (new[] { part }, part.Name)
            : (PartCatalog.All, "全パーツ");
    }

    private void ExportPdf_Click(object sender, RoutedEventArgs e)
    {
        var (parts, partName) = SelectedParts();
        var dlg = new SaveFileDialog
        {
            Filter = "PDF (*.pdf)|*.pdf",
            FileName = $"{SafeFileName(_session.Blueprint.Meta.Name)}_{partName}.pdf",
        };
        if (dlg.ShowDialog(this) != true) return;
        try
        {
            var pages = OutputDocument.ForParts(_session.Blueprint, parts);
            PdfExporter.Export(dlg.FileName, pages, $"{_session.Blueprint.Meta.Name} {partName}");
            StatusText.Text = $"PDF を出力しました（{pages.Count} ページ）: {dlg.FileName}";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
            MessageBox.Show(this, ex.Message, "PDF を出力できませんでした", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void ExportSvg_Click(object sender, RoutedEventArgs e)
    {
        var (parts, partName) = SelectedParts();
        var dlg = new SaveFileDialog
        {
            Filter = "SVG (*.svg)|*.svg",
            FileName = $"{SafeFileName(_session.Blueprint.Meta.Name)}_{partName}.svg",
        };
        if (dlg.ShowDialog(this) != true) return;
        try
        {
            var pages = OutputDocument.ForParts(_session.Blueprint, parts);
            string dir = System.IO.Path.GetDirectoryName(dlg.FileName)!;
            string stem = System.IO.Path.GetFileNameWithoutExtension(dlg.FileName);
            // One page: the file as named. More: one file per page, name_p1.svg, name_p2.svg, … (the dialog only asked
            // about name.svg, so ask here before replacing any of those)
            var files = pages.Count == 1
                ? new[] { dlg.FileName }
                : Enumerable.Range(1, pages.Count).Select(i => System.IO.Path.Combine(dir, $"{stem}_p{i}.svg")).ToArray();
            var existing = pages.Count == 1 ? new List<string>() : files.Where(File.Exists).ToList();
            if (existing.Count > 0 && MessageBox.Show(this,
                    $"{pages.Count} ページを {stem}_p1.svg〜{stem}_p{pages.Count}.svg に書き出します。次のファイルは上書きされます。よろしいですか？\n\n" +
                    string.Join("\n", existing.Select(System.IO.Path.GetFileName)),
                    "SVG を出力", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK)
                return;
            for (int i = 0; i < pages.Count; i++)
                AtomicFile.WriteAllText(files[i], SvgWriter.Write(pages[i]));
            StatusText.Text = pages.Count == 1
                ? "SVG を出力しました: " + dlg.FileName
                : $"SVG を出力しました（{pages.Count} ファイル: {stem}_p1.svg〜）: {dir}";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            MessageBox.Show(this, ex.Message, "SVG を出力できませんでした", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void Undo_Click(object sender, RoutedEventArgs e) { _session.Undo(); Autosave(); }
    private void Redo_Click(object sender, RoutedEventArgs e) { _session.Redo(); Autosave(); }
    /// <summary>
    /// Zooms to the parts being edited (shown with 編集 checked) together; to the whole design when none or all of them
    /// are. Only the zoom changes: the view keeps how it is turned and mirrored.
    /// </summary>
    private void FitView()
    {
        var editing = PartCatalog.All.Where(p => !_session.HiddenParts.Contains(p.Id) && !_session.LockedParts.Contains(p.Id)).ToList();
        Canvas.FitTo(_session.Scene.PartsBounds(_session.Blueprint, editing));
    }

    private void Labels_Click(object sender, RoutedEventArgs e)
    {
        var menu = LabelsButton.ContextMenu!;
        menu.PlacementTarget = LabelsButton;
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        menu.IsOpen = true;
    }

    private void LabelItem_Click(object sender, RoutedEventArgs e) => ApplyLabels();

    private void AllLabelsOn_Click(object sender, RoutedEventArgs e) => SetAllLabels(true);
    private void AllLabelsOff_Click(object sender, RoutedEventArgs e) => SetAllLabels(false);

    private void SetAllLabels(bool visible)
    {
        BodyLabelsItem.IsChecked = ArmLabelsItem.IsChecked = ViewLabelsItem.IsChecked = visible;
        ApplyLabels();
    }

    /// <summary>The labels menu's checks onto the editor; the button reads 一部 / なし when some or all are hidden.</summary>
    private void ApplyLabels()
    {
        _session.SetLabelsVisible(LabelKind.BodyLine, BodyLabelsItem.IsChecked);
        _session.SetLabelsVisible(LabelKind.ArmLine, ArmLabelsItem.IsChecked);
        _session.SetLabelsVisible(LabelKind.ViewName, ViewLabelsItem.IsChecked);
        int on = new[] { BodyLabelsItem, ArmLabelsItem, ViewLabelsItem }.Count(i => i.IsChecked);
        LabelsButton.Content = on switch { 3 => "📏 基準線・名前 ▾", 0 => "📏 基準線・名前：なし ▾", _ => "📏 基準線・名前：一部 ▾" };
    }

    private void RotateLeft_Click(object sender, RoutedEventArgs e) => RotateView(false);
    private void RotateRight_Click(object sender, RoutedEventArgs e) => RotateView(true);

    /// <summary>Turns the view a quarter turn, e.g. the palm fingers up (twice) or the sole toes up (once to the right).</summary>
    private void RotateView(bool clockwise)
    {
        // The badge at the top right of the canvas says how the view is turned; the status bar keeps its message
        Canvas.Rotate(clockwise);
        Canvas.Focus();
    }

    private void ShowAllHandles_Changed(object sender, RoutedEventArgs e)
    {
        Canvas.HandleDisplay = ShowAllHandlesBox.IsChecked == true ? HandleDisplay.All : HandleDisplay.Nearest;
        Canvas.Focus();
    }

    /// <summary>
    /// Number keys focus a part, in the parts list's order: 0 the whole doll, 1 頭 … 9 足 (the top row or the number
    /// pad). Not while typing in a text box, where the digits are input, and not with Ctrl / Alt / Shift.
    /// </summary>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || Keyboard.Modifiers != ModifierKeys.None) return;
        if (Keyboard.FocusedElement is System.Windows.Controls.Primitives.TextBoxBase or PasswordBox or ComboBox) return;
        int digit = e.Key switch
        {
            >= Key.D0 and <= Key.D9 => e.Key - Key.D0,
            >= Key.NumPad0 and <= Key.NumPad9 => e.Key - Key.NumPad0,
            _ => -1,
        };
        if (digit < 0 || digit > PartCatalog.All.Count) return;
        if (digit == 0) FocusAll();
        else Focus(PartCatalog.All[digit - 1]);
        e.Handled = true;
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!ConfirmDiscard()) e.Cancel = true;
        else WindowSizeStore.Save(this, PartsSection);
        base.OnClosing(e);
    }

    private void DeletePoints_Click(object sender, RoutedEventArgs e)
    {
        Canvas.DeleteSelected();
        Canvas.Focus();
    }

    private readonly Dictionary<string, (CheckBox Shown, CheckBox Editable)> _partRows = new();

    /// <summary>
    /// Focus on one part (D19): only it editable, the others faint and locked, the view zoomed to it. A one-off
    /// change of the checkboxes, not a mode; the view keeps how it is turned and mirrored.
    /// </summary>
    private void Focus(PartDefinition part)
    {
        _session.FocusPart(part.Id);
        SyncPartBoxes();
        FitView(); // only this part is editable now: zooms to it
        StatusText.Text = $"{part.Name}だけを編集できるようにしました（ほかのパーツは薄く表示してロック）。「全体」の「集中」ですべて編集できるように戻せます。";
        Canvas.Focus();
    }

    /// <summary>The 全体 row's 集中: every part shown and editable, the whole design in view.</summary>
    private void FocusAll()
    {
        _session.FocusAll();
        SyncPartBoxes();
        FitView(); // every part editable: the whole design
        StatusText.Text = "すべてのパーツを表示して編集できるようにしました。";
        Canvas.Focus();
    }

    private void Mirror_Changed(object sender, RoutedEventArgs e)
    {
        // Said by the badge at the top right of the canvas, as for turning
        Canvas.Mirror = MirrorBox.IsChecked == true;
        Canvas.Focus();
    }

    /// <summary>The 表示 / 編集 checkboxes as the session has them (after a focus changed them).</summary>
    private void SyncPartBoxes()
    {
        foreach (var (id, (shown, editable)) in _partRows)
        {
            shown.IsChecked = !_session.HiddenParts.Contains(id);
            editable.IsChecked = !_session.LockedParts.Contains(id);
            editable.IsEnabled = shown.IsChecked == true;
        }
        var shownParts = PartCatalog.All.Where(p => !_session.HiddenParts.Contains(p.Id)).ToList();
        _wholeShown.IsChecked = shownParts.Count == PartCatalog.All.Count ? true : shownParts.Count == 0 ? false : null;
        int editableCount = shownParts.Count(p => !_session.LockedParts.Contains(p.Id));
        _wholeEditable.IsChecked = editableCount == shownParts.Count ? true : editableCount == 0 ? false : null;
        _wholeEditable.IsEnabled = shownParts.Count > 0;
    }

    private TextBlock _wholeName = null!;
    private CheckBox _wholeShown = null!;
    private CheckBox _wholeEditable = null!;
    private Button _wholeFocus = null!;
}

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
using Microsoft.Win32;

namespace DollBlueprintAtelier;

public partial class MainWindow : Window
{
    public static readonly RoutedCommand UndoCommand = new();
    public static readonly RoutedCommand RedoCommand = new();
    public static readonly RoutedCommand SaveCommand = new();
    public static readonly RoutedCommand OpenCommand = new();

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>Work in progress is kept here after every change and restored on the next start (SPEC 5).</summary>
    private static readonly string AutosavePath = System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DollBlueprintAtelier", "autosave" + BlueprintJson.FileExtension);

    private readonly EditorSession _session;
    private string? _filePath;
    private bool _updatingUi;

    public MainWindow()
    {
        InitializeComponent();
        CommandBindings.Add(new CommandBinding(UndoCommand, (_, _) => _session!.Undo()));
        CommandBindings.Add(new CommandBinding(RedoCommand, (_, _) => _session!.Redo()));
        CommandBindings.Add(new CommandBinding(SaveCommand, (_, _) => Save(false)));
        CommandBindings.Add(new CommandBinding(OpenCommand, (_, _) => Open_Click(this, new RoutedEventArgs())));

        _session = new EditorSession(LoadAutosave() ?? BlueprintGenerator.Create("1/4", 6.5));
        _session.Changed += (_, _) => RefreshPanel();
        Canvas.Session = _session;
        Canvas.DragCompleted += (_, _) => Autosave();
        RefreshPanel();
        UpdateTitle();
    }

    private static Blueprint? LoadAutosave()
    {
        try
        {
            return File.Exists(AutosavePath) ? BlueprintJson.Deserialize(File.ReadAllText(AutosavePath)) : null;
        }
        catch (Exception)
        {
            return null; // a broken autosave must never block starting the app
        }
    }

    private void Autosave()
    {
        try
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(AutosavePath)!);
            File.WriteAllText(AutosavePath, BlueprintJson.Serialize(_session.Blueprint));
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
        SelectByTag(ScaleBox, bp.Params.ScalePreset);
        HeightBox.Text = bp.Params.TotalHeight.ToString("0.#", Inv);
        HeadsBox.Text = bp.Params.HeadsTall.ToString("0.##", Inv);
        SelectByTag(PaperBox, bp.Print.Paper.ToString());
        SelectByTag(OrientationBox, bp.Print.Orientation.ToString());
        _updatingUi = false;

        SelectionTitle.Text = _session.SelectedTitle();
        SelectionFields.Children.Clear();
        foreach (var v in _session.SelectedValues())
        {
            var row = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
            var unit = new TextBlock { Text = v.Unit, Width = 28, Margin = new Thickness(4, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(unit, Dock.Right);
            var box = new TextBox { Text = v.Get().ToString("0.0", Inv), Width = 70 };
            DockPanel.SetDock(box, Dock.Right);
            void Commit()
            {
                if (TryParse(box.Text, out double value) && Math.Abs(value - v.Get()) > 1e-9)
                {
                    v.Set(value);
                    Autosave();
                }
                else box.Text = v.Get().ToString("0.0", Inv);
            }
            box.KeyDown += (_, e) => { if (e.Key == Key.Enter) Commit(); };
            box.LostFocus += (_, _) => Commit();
            row.Children.Add(unit);
            row.Children.Add(box);
            row.Children.Add(new TextBlock { Text = v.Label, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center });
            SelectionFields.Children.Add(row);
        }
        UpdateTitle();
    }

    private static void SelectByTag(ComboBox box, string tag)
    {
        foreach (ComboBoxItem item in box.Items)
            if ((string)item.Tag == tag) { box.SelectedItem = item; return; }
    }

    private static string SelectedTag(ComboBox box) => (string)((ComboBoxItem)box.SelectedItem).Tag;

    private static bool TryParse(string text, out double value) =>
        double.TryParse(text.Trim().Replace('，', '.').Replace(',', '.'), NumberStyles.Float, Inv, out value);

    private void NameBox_LostFocus(object sender, RoutedEventArgs e)
    {
        string name = NameBox.Text.Trim();
        if (name.Length == 0 || name == _session.Blueprint.Meta.Name) return;
        _session.Blueprint.Meta.Name = name;
        _session.IsDirty = true;
        Autosave();
    }

    private void ScaleBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_updatingUi || ScaleBox.SelectedItem is null) return;
        string tag = SelectedTag(ScaleBox);
        if (ProportionTable.ScalePresets.TryGetValue(tag, out double h)) HeightBox.Text = h.ToString("0.#", Inv);
        HeightBox.IsReadOnly = tag != "custom";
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
        if (MessageBox.Show(this, "基準線・関節・輪郭を初期値で作り直します。手で調整した内容は消えます（元に戻すで取り消せます）。よろしいですか？",
                "骨組みを再生成", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK)
            return;

        var old = _session.Blueprint;
        var bp = BlueprintGenerator.Create(SelectedTag(ScaleBox), heads, height);
        bp.Meta = old.Meta;
        bp.Print = old.Print;
        _session.Replace(bp);
        _session.IsDirty = true;
        Canvas.FitToView();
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
        _session.Replace(BlueprintGenerator.Create("1/4", 6.5), keepUndo: false);
        _session.IsDirty = false;
        Canvas.FitToView();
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
            Canvas.FitToView();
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
            _session.Blueprint.Meta.UpdatedAt = DateTimeOffset.Now;
            File.WriteAllText(path, BlueprintJson.Serialize(_session.Blueprint));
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

    private void ExportPdf_Click(object sender, RoutedEventArgs e)
    {
        var part = PartCatalog.Thigh;
        var dlg = new SaveFileDialog
        {
            Filter = "PDF (*.pdf)|*.pdf",
            FileName = $"{SafeFileName(_session.Blueprint.Meta.Name)}_{part.Name}.pdf",
        };
        if (dlg.ShowDialog(this) != true) return;
        try
        {
            var pages = OutputDocument.ForPart(_session.Blueprint, part);
            PdfExporter.Export(dlg.FileName, pages, $"{_session.Blueprint.Meta.Name} {part.Name}");
            StatusText.Text = $"PDF を出力しました（{pages.Count} ページ）: {dlg.FileName}";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
            MessageBox.Show(this, ex.Message, "PDF を出力できませんでした", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void ExportSvg_Click(object sender, RoutedEventArgs e)
    {
        var part = PartCatalog.Thigh;
        var dlg = new SaveFileDialog
        {
            Filter = "SVG (*.svg)|*.svg",
            FileName = $"{SafeFileName(_session.Blueprint.Meta.Name)}_{part.Name}.svg",
        };
        if (dlg.ShowDialog(this) != true) return;
        try
        {
            var pages = OutputDocument.ForPart(_session.Blueprint, part);
            string dir = System.IO.Path.GetDirectoryName(dlg.FileName)!;
            string stem = System.IO.Path.GetFileNameWithoutExtension(dlg.FileName);
            // One file per page: name_p1.svg, name_p2.svg, …
            for (int i = 0; i < pages.Count; i++)
                File.WriteAllText(System.IO.Path.Combine(dir, $"{stem}_p{i + 1}.svg"), SvgWriter.Write(pages[i]));
            StatusText.Text = $"SVG を出力しました（{pages.Count} ファイル）: {dir}";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            MessageBox.Show(this, ex.Message, "SVG を出力できませんでした", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void Undo_Click(object sender, RoutedEventArgs e) { _session.Undo(); Autosave(); }
    private void Redo_Click(object sender, RoutedEventArgs e) { _session.Redo(); Autosave(); }
    private void Fit_Click(object sender, RoutedEventArgs e) => Canvas.FitToView();

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!ConfirmDiscard()) e.Cancel = true;
        base.OnClosing(e);
    }
}

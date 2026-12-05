using System.Windows;

namespace DollBlueprintAtelier;

/// <summary>「バージョン情報」: the app name, version, author, and the manual and license next to the exe.</summary>
public partial class AboutWindow : Window
{
    public AboutWindow()
    {
        InitializeComponent();
    }

    private void Manual_Click(object sender, RoutedEventArgs e) => Open(AppInfo.ManualFile);
    private void License_Click(object sender, RoutedEventArgs e) => Open(AppInfo.LicenseFile);

    private void Open(string fileName)
    {
        if (!AppInfo.OpenDocument(fileName))
        {
            MessageBox.Show(this, $"{fileName} を開けませんでした。アプリ（exe）と同じフォルダーにあるか確かめてください。",
                "バージョン情報", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}

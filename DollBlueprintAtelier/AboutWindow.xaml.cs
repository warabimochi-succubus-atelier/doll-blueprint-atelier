using System.Windows;
using System.Windows.Navigation;

namespace DollBlueprintAtelier;

/// <summary>「バージョン情報」: the app name, version, author, the manual and license next to the exe, and links to GitHub.</summary>
public partial class AboutWindow : Window
{
    public AboutWindow()
    {
        InitializeComponent();
    }

    private void Manual_Click(object sender, RoutedEventArgs e) => Open(AppInfo.ManualFile);
    private void License_Click(object sender, RoutedEventArgs e) => Open(AppInfo.LicenseFile);

    /// <summary>The file next to the exe, or its page on GitHub when it is not there.</summary>
    private void Open(string fileName)
    {
        if (AppInfo.OpenDocument(fileName)) return;
        OpenUrl(AppInfo.DocumentUrl(fileName));
    }

    private void OnRequestNavigate(object sender, RequestNavigateEventArgs e)
    {
        e.Handled = true;
        OpenUrl(e.Uri.AbsoluteUri);
    }

    private void OpenUrl(string url)
    {
        if (!AppInfo.OpenInBrowser(url))
        {
            MessageBox.Show(this, $"ブラウザを開けませんでした。\n\n{url}", "バージョン情報",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}

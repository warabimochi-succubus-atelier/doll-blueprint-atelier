using System.Windows;

namespace DollBlueprintAtelier;

/// <summary>「バージョン情報」: the app name, version, author and where the user guide is.</summary>
public partial class AboutWindow : Window
{
    public AboutWindow()
    {
        InitializeComponent();
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}

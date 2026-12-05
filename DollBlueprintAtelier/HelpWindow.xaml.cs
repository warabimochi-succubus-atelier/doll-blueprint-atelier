using System.Windows;
using System.Windows.Input;

namespace DollBlueprintAtelier;

/// <summary>
/// 「操作のしかた」: how to show and edit parts, move points and the view, and what each mark on the canvas means.
/// A window of its own instead of a section of the side panel: it is read while learning, not at every edit.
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
    }
}

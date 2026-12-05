using System.Windows;

namespace DollBlueprintAtelier;

public partial class App : Application
{
    static App()
    {
        // Tooltips wait a second instead of 0.4 s: the long explanations on the toolbar and the parts list then come up
        // when the mouse rests on a control, not every time it passes over one on the way somewhere else
        System.Windows.Controls.ToolTipService.InitialShowDelayProperty.OverrideMetadata(
            typeof(FrameworkElement), new FrameworkPropertyMetadata(1000));
    }
}

using System.Windows;
using System.Windows.Threading;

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

    protected override void OnStartup(StartupEventArgs e)
    {
        DispatcherUnhandledException += OnUnhandledException;
        base.OnStartup(e);
    }

    private readonly Queue<DateTime> _recentErrors = new();
    private bool _showingError;

    /// <summary>
    /// An error nothing else caught: said in a message instead of the app vanishing without a word, and the app keeps
    /// going (the work is autosaved after every change). When errors keep coming (e.g. from drawing, every frame) the
    /// app closes after saying so, rather than showing the message over and over.
    /// </summary>
    private void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        e.Handled = true;
        if (_showingError) return; // one message at a time
        var now = DateTime.Now;
        _recentErrors.Enqueue(now);
        while (_recentErrors.Peek() < now.AddSeconds(-30)) _recentErrors.Dequeue();
        bool tooMany = _recentErrors.Count >= 3;
        string detail = $"{e.Exception.GetType().Name}: {e.Exception.Message}";
        _showingError = true;
        try
        {
            var owner = MainWindow is { IsLoaded: true } w ? w : null;
            string text = tooMany
                ? "思いがけないエラーが続いたため、アプリを終了します。最後に自動保存した作業は、次に起動したときに戻ります。\n\n" + detail
                : "思いがけないエラーが起きました。作業は続けられますが、念のため保存しておいてください。\n\n" + detail;
            if (owner is null) MessageBox.Show(text, "Doll Blueprint Atelier", MessageBoxButton.OK, MessageBoxImage.Error);
            else MessageBox.Show(owner, text, "Doll Blueprint Atelier", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            _showingError = false;
        }
        // Closing without asking about unsaved changes: the state may be broken, and the autosave keeps the work
        if (tooMany) Environment.Exit(1);
    }
}

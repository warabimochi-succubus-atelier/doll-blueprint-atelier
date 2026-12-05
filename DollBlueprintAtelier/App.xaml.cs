using System.Diagnostics;
using System.Runtime.InteropServices;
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

    /// <summary>Held while this copy of the app runs; a second copy finds it taken.</summary>
    private Mutex? _instance;

    protected override void OnStartup(StartupEventArgs e)
    {
        DispatcherUnhandledException += OnUnhandledException;
        base.OnStartup(e);
        // One copy at a time: two windows would write the same autosave in turn, and the next start would bring back
        // only the one written last. A second start brings the open window to the front instead.
        _instance = new Mutex(true, @"Local\DollBlueprintAtelier.Instance", out bool first);
        if (!first)
        {
            _instance.Dispose();
            _instance = null;
            if (!ActivateRunningCopy())
                MessageBox.Show("Doll Blueprint Atelier はすでに開いています。タスクバーから前の画面に切り替えてください。",
                    "Doll Blueprint Atelier", MessageBoxButton.OK, MessageBoxImage.Information);
            Shutdown();
            return;
        }
        new MainWindow().Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (_instance is not null)
        {
            _instance.ReleaseMutex();
            _instance.Dispose();
        }
        base.OnExit(e);
    }

    /// <summary>Brings the window of the copy already running to the front; false when it has none to show.</summary>
    private static bool ActivateRunningCopy()
    {
        using var self = Process.GetCurrentProcess();
        foreach (var other in Process.GetProcessesByName(self.ProcessName))
        {
            using (other)
            {
                if (other.Id == self.Id || other.MainWindowHandle == IntPtr.Zero) continue;
                if (IsIconic(other.MainWindowHandle)) ShowWindow(other.MainWindowHandle, SwRestore);
                SetForegroundWindow(other.MainWindowHandle);
                return true;
            }
        }
        return false;
    }

    private const int SwRestore = 9;

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsIconic(IntPtr hWnd);

    private readonly Queue<DateTime> _recentErrors = new();
    private bool _showingError;

    /// <summary>
    /// An error nothing else caught: said in a message instead of the app vanishing without a word, and the app keeps
    /// going (the work is autosaved after every change). The app closes after saying so when errors keep coming (e.g.
    /// from drawing, every frame), rather than showing the message over and over, and when the error comes while it
    /// is starting: with no window up there is nothing to go on with, and it would stay running with no way to close it.
    /// </summary>
    private void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        e.Handled = true;
        if (_showingError) return; // one message at a time
        var now = DateTime.Now;
        _recentErrors.Enqueue(now);
        while (_recentErrors.Peek() < now.AddSeconds(-30)) _recentErrors.Dequeue();
        bool starting = MainWindow is not { IsLoaded: true };
        bool closing = starting || _recentErrors.Count >= 3;
        string detail = $"{e.Exception.GetType().Name}: {e.Exception.Message}";
        _showingError = true;
        try
        {
            string text = starting
                ? "起動中にエラーが起きたため、アプリを終了します。\n\n" + detail
                : closing
                    ? "思いがけないエラーが続いたため、アプリを終了します。最後に自動保存した作業は、次に起動したときに戻ります。\n\n" + detail
                    : "思いがけないエラーが起きました。作業は続けられますが、念のため保存しておいてください。\n\n" + detail;
            if (starting) MessageBox.Show(text, "Doll Blueprint Atelier", MessageBoxButton.OK, MessageBoxImage.Error);
            else MessageBox.Show(MainWindow!, text, "Doll Blueprint Atelier", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            _showingError = false;
        }
        // Closing without asking about unsaved changes: the state may be broken, and the autosave keeps the work
        if (closing) Environment.Exit(1);
    }
}

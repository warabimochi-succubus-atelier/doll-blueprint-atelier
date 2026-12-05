using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace DollBlueprintAtelier;

/// <summary>
/// Space held with the mouse over a canvas: a left drag then pans, as in drawing apps (and on a trackpad, which has no
/// middle button). Watched at the window, before the focused control sees the key, so Space does not also press a
/// focused button or tick a focused checkbox; not while typing in a text box, where it is a space.
/// </summary>
internal static class SpacePanKey
{
    public static void Attach(Window window, FrameworkElement canvas, Action<bool> setHeld)
    {
        bool held = false;
        void Set(bool value)
        {
            if (held == value) return;
            held = value;
            setHeld(value);
        }
        window.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Space || Keyboard.Modifiers != ModifierKeys.None) return;
            if (!held && (!canvas.IsMouseOver || Keyboard.FocusedElement is TextBoxBase or PasswordBox)) return;
            Set(true);
            e.Handled = true; // key repeats too
        };
        window.PreviewKeyUp += (_, e) =>
        {
            if (e.Key != Key.Space || !held) return;
            Set(false);
            e.Handled = true;
        };
        // The key-up is never seen when another window takes the keyboard meanwhile
        window.Deactivated += (_, _) => Set(false);
    }
}

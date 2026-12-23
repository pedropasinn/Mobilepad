using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;

namespace Mobilepad.Companion.Gui;

/// <summary>Avalonia application: Fluent's dark controls under the companion's own painted look.</summary>
internal sealed class App : Application
{
    /// <summary>Builds the first window once the desktop lifetime exists.</summary>
    public static Func<Window>? CreateMainWindow { get; set; }

    public override void Initialize()
    {
        RequestedThemeVariant = ThemeVariant.Dark;
        Styles.Add(new FluentTheme());
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop && CreateMainWindow is not null)
        {
            desktop.ShutdownMode = ShutdownMode.OnMainWindowClose;
            desktop.MainWindow = CreateMainWindow();
        }
        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>
    /// Builds the main window again, for a new language: texts are read once per window. The new one is the main window before the old one closes, so the app keeps running.
    /// </summary>
    public static void Rebuild()
    {
        if (Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop || CreateMainWindow is null) return;
        var old = desktop.MainWindow;
        var window = CreateMainWindow();
        if (old is not null) (window.Width, window.Height) = (old.Bounds.Width, old.Bounds.Height);
        desktop.MainWindow = window;
        window.Show();
        old?.Close();
    }

    public static WindowIcon WindowIcon() => new(AssetLoader.Open(new Uri("avares://mobilepad-companion/Gui/Assets/icon.png")));

    /// <summary>Read-only log text on the painted well: no box of its own.</summary>
    public static void StyleLog(TextBox box)
    {
        StyleField(box);
        box.IsReadOnly = true;
        box.AcceptsReturn = true;
        box.TextWrapping = TextWrapping.Wrap;
        box.VerticalContentAlignment = Avalonia.Layout.VerticalAlignment.Top;
        box.Foreground = Brush(Palette.Muted);
        box.Resources["TextControlForeground"] = Brush(Palette.Muted);
        box.Resources["TextControlForegroundPointerOver"] = Brush(Palette.Muted);
        box.Resources["TextControlForegroundFocused"] = Brush(Palette.Muted);
        ScrollViewer.SetVerticalScrollBarVisibility(box, Avalonia.Controls.Primitives.ScrollBarVisibility.Auto);
    }

    /// <summary>Text box drawn by the window (the well behind it): transparent, borderless, Lab colours.</summary>
    public static void StyleField(TextBox box)
    {
        var clear = Brushes.Transparent;
        foreach (var state in new[] { "", "PointerOver", "Focused", "Disabled" })
        {
            box.Resources[$"TextControlBackground{state}"] = clear;
            box.Resources[$"TextControlBorderBrush{state}"] = clear;
            box.Resources[$"TextControlForeground{state}"] = Brush(state == "Disabled" ? Palette.Faint : Palette.Text);
            box.Resources[$"TextControlPlaceholderForeground{state}"] = Brush(state == "Disabled" ? Palette.Well : Palette.Faint);
        }
        box.Resources["TextControlSelectionHighlightColor"] = Brush(Palette.Accent);
        box.Background = clear;
        box.BorderThickness = new Thickness(0);
        box.MinHeight = 0;
        box.Padding = new Thickness(6, 5);
        box.VerticalContentAlignment = Avalonia.Layout.VerticalAlignment.Center;
        box.CaretBrush = Brush(Palette.AccentLight);
    }

    private static SolidColorBrush Brush(System.Drawing.Color c) => new(Gdi.C(c));
}

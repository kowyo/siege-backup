using System.Runtime.InteropServices;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Windows.Graphics;

// To learn more about WinUI, the WinUI project structure,
// and more about our project templates, see: http://aka.ms/winui-project-info.

namespace SiegeBackup;

/// <summary>
/// The application window. This hosts a Frame that displays pages. Add your
/// UI and logic to MainPage.xaml / MainPage.xaml.cs instead of here so you
/// can use Page features such as navigation events and the Loaded lifecycle.
/// </summary>
public sealed partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);

        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.IsResizable = false;
            presenter.IsMaximizable = false;
        }

        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "Siege2026.ico"));
        var area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        var scale = Math.Max(GetDpiForWindow(WinRT.Interop.WindowNative.GetWindowHandle(this)), 96) / 96.0;
        var width = Math.Min((int)(860 * scale), area.Width);
        var height = Math.Min((int)(610 * scale), area.Height);
        AppWindow.MoveAndResize(new RectInt32(
            area.X + (area.Width - width) / 2, area.Y + (area.Height - height) / 2, width, height));

        // Navigate the root frame to the main page on startup.
        RootFrame.Content = new MainPage(AppWindow.Id);

        if (AppWindowTitleBar.IsCustomizationSupported())
        {
            RootFrame.Loaded += (_, _) => UpdateTitleBarTheme();
            RootFrame.ActualThemeChanged += (_, _) => UpdateTitleBarTheme();
            UpdateTitleBarTheme();
        }
    }

    private void UpdateTitleBarTheme()
    {
        AppWindow.TitleBar.PreferredTheme = RootFrame.ActualTheme == ElementTheme.Dark
            ? TitleBarTheme.Dark
            : TitleBarTheme.Light;
    }

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(nint window);
}

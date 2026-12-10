using System.ComponentModel;
using System.Diagnostics;
using System.Security.Principal;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Windows.Storage.Pickers;

// To learn more about WinUI, the WinUI project structure,
// and more about our project templates, see: http://aka.ms/winui-project-info.

namespace SiegeBackup;

/// <summary>
/// The main content page displayed inside the application window.
/// Add your UI logic, event handlers, and data binding here.
/// </summary>
public sealed partial class MainPage : Page
{
    private readonly WindowId windowId;
    private bool busy;

    public MainPage(WindowId windowId)
    {
        InitializeComponent();
        this.windowId = windowId;
        ResetFolders_Click(this, new RoutedEventArgs());
    }

    private GameFolders Folders => new(SettingsPath.Text.Trim(), SavesPath.Text.Trim());

    private void Cards_SizeChanged(object sender, SizeChangedEventArgs args)
    {
        var wide = args.NewSize.Width >= 610;
        Grid.SetColumnSpan(BackupCard, wide ? 1 : 2);
        Grid.SetColumnSpan(RestoreCard, wide ? 1 : 2);
        Grid.SetColumn(RestoreCard, wide ? 1 : 0);
        Grid.SetRow(RestoreCard, wide ? 0 : 1);
    }

    private void ResetFolders_Click(object sender, RoutedEventArgs args)
    {
        var defaults = GameFolders.Default;
        SettingsPath.Text = defaults.Settings;
        SavesPath.Text = defaults.Saves;
    }

    private async void BrowseSettings_Click(object sender, RoutedEventArgs args) =>
        await RunAsync(async () =>
        {
            var folder = await PickFolderAsync();
            if (folder is not null)
                SettingsPath.Text = folder;
        });

    private async void BrowseSaves_Click(object sender, RoutedEventArgs args) =>
        await RunAsync(async () =>
        {
            var folder = await PickFolderAsync();
            if (folder is not null)
                SavesPath.Text = folder;
        });

    private async Task<string?> PickFolderAsync() =>
        (await new FolderPicker(windowId).PickSingleFolderAsync())?.Path;

    private async void BackUp_Click(object sender, RoutedEventArgs args) =>
        await RunAsync(async () =>
        {
            EnsureGameClosed();
            var picker = new FileSavePicker(windowId)
            {
                SuggestedFileName = $"Siege Backup {DateTime.Now:yyyy-MM-dd HH-mm}",
                SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
                DefaultFileExtension = ".zip"
            };
            picker.FileTypeChoices.Add("ZIP archive", new List<string> { ".zip" });
            var choice = await picker.PickSaveFileAsync();
            if (choice is null)
                return;
            var folders = Folders;
            WorkProgress.Visibility = Visibility.Visible;
            var count = await Task.Run(() => Snapshot.BackUp(folders, choice.Path));
            Message(InfoBarSeverity.Success, "Backup created",
                $"{count} files saved to {choice.Path}", Path.GetDirectoryName(choice.Path));
        });

    private async void OpenZip_Click(object sender, RoutedEventArgs args) =>
        await RunAsync(async () =>
        {
            var picker = new FileOpenPicker(windowId);
            picker.FileTypeFilter.Add(".zip");
            var choice = await picker.PickSingleFileAsync();
            if (choice is not null)
                await PreviewAndRestoreAsync(choice.Path);
        });

    private async void OpenFolder_Click(object sender, RoutedEventArgs args) =>
        await RunAsync(async () =>
        {
            var folder = await PickFolderAsync();
            if (folder is not null)
                await PreviewAndRestoreAsync(folder);
        });

    private async Task PreviewAndRestoreAsync(string source)
    {
        var entries = await Task.Run(() =>
        {
            using var snapshot = new Snapshot.BackupSource(source);
            return snapshot.Entries;
        });
        var accounts = entries.Select(Snapshot.Account).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var profiles = new ComboBox
        {
            Header = "Ubisoft account",
            HorizontalAlignment = HorizontalAlignment.Stretch,
            ItemsSource = accounts,
            SelectedIndex = 0
        };
        var summary = new TextBlock { TextWrapping = TextWrapping.Wrap };
        IReadOnlyList<SaveEntry> Selection() => entries.Where(entry =>
            string.Equals(Snapshot.Account(entry), profiles.SelectedItem as string, StringComparison.OrdinalIgnoreCase)).ToArray();
        void UpdateSummary()
        {
            var selected = Selection();
            var settings = selected.Count(Snapshot.IsSettings);
            var saves = selected.Count - settings;
            summary.Text = $"{settings} settings {(settings == 1 ? "file" : "files")} and " +
                $"{saves} launcher {(saves == 1 ? "save" : "saves")}. " +
                "Existing files will be backed up before they are replaced.";
        }
        profiles.SelectionChanged += (_, _) => UpdateSummary();
        UpdateSummary();
        var content = new StackPanel { Spacing = 14 };
        content.Children.Add(profiles);
        content.Children.Add(summary);
        content.Children.Add(new TextBlock
        {
            Text = "Before restoring, disable Ubisoft cloud save sync, then close Siege and Ubisoft Connect. " +
                "If Ubisoft Connect later asks which save to keep, choose Local save.",
            TextWrapping = TextWrapping.Wrap
        });
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = "Review restore",
            Content = content,
            PrimaryButtonText = "Restore files",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
            return;
        EnsureGameClosed(closeLauncher: true);
        var folders = Folders;
        var selection = Selection();
        WorkProgress.Visibility = Visibility.Visible;
        var recovery = await Task.Run(() => Snapshot.Restore(source, folders, selection));
        var text = $"{selection.Count} files restored. Open Siege to check your settings and operator customization.";
        Message(InfoBarSeverity.Success, "Restore complete",
            recovery.Length == 0 ? text : $"{text} Previous files: {recovery}",
            recovery.Length == 0 ? null : recovery);
    }

    private async Task RunAsync(Func<Task> work)
    {
        if (busy)
            return;
        busy = true;
        SetActionsEnabled(false);
        Status.IsOpen = false;
        try
        {
            await work();
        }
        catch (UnauthorizedAccessException error)
        {
            using var identity = WindowsIdentity.GetCurrent();
            if (new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator))
                Message(InfoBarSeverity.Error, "Access denied", error.Message);
            else
            {
                var retry = new ContentDialog
                {
                    XamlRoot = XamlRoot,
                    Title = "Windows denied access",
                    Content = new TextBlock
                    {
                        Text = "If the game folders are protected, restart Siege Backup as administrator " +
                            "and open your backup again.",
                        TextWrapping = TextWrapping.Wrap
                    },
                    PrimaryButtonText = "Restart as administrator",
                    CloseButtonText = "Cancel",
                    DefaultButton = ContentDialogButton.Close
                };
                if (await retry.ShowAsync() == ContentDialogResult.Primary)
                    RestartAsAdministrator();
                else
                    Message(InfoBarSeverity.Error, "Access denied", error.Message);
            }
        }
        catch (Exception error)
        {
            Message(InfoBarSeverity.Error, "Could not complete the operation", error.Message);
        }
        finally
        {
            WorkProgress.Visibility = Visibility.Collapsed;
            SetActionsEnabled(true);
            busy = false;
        }
    }

    private void SetActionsEnabled(bool enabled)
    {
        CreateBackup.IsEnabled = enabled;
        OpenBackup.IsEnabled = enabled;
        OpenFolder.IsEnabled = enabled;
        GameFolderOptions.IsEnabled = enabled;
    }

    private void RestartAsAdministrator()
    {
        try
        {
            Process.Start(new ProcessStartInfo(Environment.ProcessPath!)
                { UseShellExecute = true, Verb = "runas" });
            Application.Current.Exit();
        }
        catch (Win32Exception error)
        {
            Message(InfoBarSeverity.Error, "Could not restart", error.Message);
        }
    }

    private void Message(InfoBarSeverity severity, string title, string text, string? folder = null)
    {
        Status.Severity = severity;
        Status.Title = title;
        Status.Message = text;
        Status.ActionButton = null;
        if (folder is not null)
        {
            var button = new Button { Content = "Show in Explorer" };
            button.Click += (_, _) => Process.Start(new ProcessStartInfo(folder) { UseShellExecute = true });
            Status.ActionButton = button;
        }
        Status.IsOpen = true;
    }

    private static void EnsureGameClosed(bool closeLauncher = false)
    {
        var processes = Process.GetProcesses();
        try
        {
            if (processes.Any(process => process.ProcessName.StartsWith("RainbowSix", StringComparison.OrdinalIgnoreCase)))
                throw new IOException("Close Rainbow Six Siege and try again.");
            if (closeLauncher && processes.Any(process => process.ProcessName is "upc" or "UbisoftConnect"))
                throw new IOException("Exit Ubisoft Connect from the system tray and try again.");
        }
        finally
        {
            foreach (var process in processes)
                process.Dispose();
        }
    }
}

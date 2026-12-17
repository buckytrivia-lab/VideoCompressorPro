using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Video_Compressor_Pro.Services;
using Windows.Storage.Pickers;

namespace Video_Compressor_Pro;

public sealed class HistoryRow
{
    public string Name { get; }
    public string Details { get; }

    internal HistoryRow(HistoryEntry item)
    {
        var sizes = $"{MainPage.Size(item.Original)} → {MainPage.Size(item.Output)}";
        Name = string.IsNullOrWhiteSpace(item.FileName) ? "Filename unavailable" : item.FileName;
        var completed = item.When.LocalDateTime;
        var day = completed.Date == DateTime.Today ? "Today" : completed.ToShortDateString();
        Details = $"{day} · {completed:HH:mm} · {sizes} · {(item.Hevc ? "HEVC" : "H.264")}";
    }
}

public sealed partial class SettingsDialog : ContentDialog
{
    private readonly MainWindow owner;
    private readonly string? path;
    internal Preferences Draft { get; }
    internal Choices Selection { get; private set; }

    internal SettingsDialog(MainWindow window, Preferences current, Choices selected, string? statePath,
        Action<int> preview)
    {
        owner = window;
        path = statePath;
        Selection = selected;
        Draft = new Preferences
        {
            Defaults = current.Defaults, Theme = current.Theme, DefaultFolder = current.DefaultFolder,
            Presets = [.. current.Presets], History = [.. current.History]
        };
        InitializeComponent();
        VersionText.Text = $"Version {typeof(SettingsDialog).Assembly.GetName().Version?.ToString(3)}";
        XamlRoot = owner.Content.XamlRoot;
        SizeBody();
        Opened += (_, _) => XamlRoot.Changed += Resized;
        Closed += (_, _) => XamlRoot.Changed -= Resized;
        RequestedTheme = ((FrameworkElement)owner.Content).RequestedTheme;
        Appearance.SelectedIndex = current.Theme;
        Appearance.SelectionChanged += (_, _) =>
        {
            Draft.Theme = Appearance.SelectedIndex;
            preview(Draft.Theme);
            RequestedTheme = ((FrameworkElement)owner.Content).RequestedTheme;
        };
        Remember.IsOn = current.RememberHistory;
        Folder.Text = Draft.DefaultFolder ?? "";
        Saved.SelectionChanged += (_, _) => Apply.IsEnabled = Remove.IsEnabled = Saved.SelectedIndex >= 0;
        RefreshPresets();
        RefreshHistory();
        Notice.Text = path == null ? "Changes are available for this session only." : "Save to apply changes. Cancel discards edits and theme previews.";
    }

    private void Resized(XamlRoot sender, XamlRootChangedEventArgs args) => SizeBody();

    private void SizeBody()
    {
        Body.Width = Math.Clamp(XamlRoot.Size.Width - 100, 210, 496);
        Pages.Height = Math.Clamp(XamlRoot.Size.Height - 270, 180, 406);
    }

    private void RefreshPresets()
    {
        var mode = Selection.Method switch
        {
            0 => $"{Selection.Value} kbps", 1 => $"{Selection.Value} MB", 2 => $"{Selection.Value} GB",
            3 => $"Reduce by {Selection.Value}%", 4 => "Maximum compression", 5 => "Balanced", _ => "Low compression"
        };
        var edge = Selection.Resolution switch { 1 => "480 px", 2 => "720 px", 3 => "1080 px", 4 => "2160 px", _ => "Original resolution" };
        var fps = Selection.Frames switch { 1 => "24 fps", 2 => "30 fps", 3 => "60 fps", _ => "Original frame rate" };
        var audio = Selection.Sound switch { 1 => "96 kbps AAC", 2 => "192 kbps AAC", 3 => "No audio", _ => "128 kbps AAC" };
        Current.Text = $"{mode} · {(Selection.Hevc ? "Prefer HEVC" : "H.264")}\n{edge} · {fps} · {audio}";
        Saved.ItemsSource = Draft.Presets.Select(x => x.Name).ToArray();
        Saved.SelectedIndex = Draft.Presets.Count - 1;
        Apply.IsEnabled = Remove.IsEnabled = Saved.SelectedIndex >= 0;
    }

    private void RefreshHistory()
    {
        Recent.ItemsSource = Draft.History.Select(x => new HistoryRow(x)).ToArray();
        Clear.IsEnabled = Draft.History.Count > 0;
        NoHistory.Visibility = Clear.IsEnabled ? Visibility.Collapsed : Visibility.Visible;
    }

    private async void Browse(object sender, RoutedEventArgs args)
    {
        try
        {
            var picker = new FolderPicker();
            picker.FileTypeFilter.Add("*");
            WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(owner));
            var folder = await picker.PickSingleFolderAsync();
            if (folder != null && folder.Path.Length > 0) Folder.Text = Draft.DefaultFolder = folder.Path;
        }
        catch (Exception) { Notice.Text = "Could not select this folder. Try another location."; }
    }

    private void ClearFolder(object sender, RoutedEventArgs args)
    {
        Draft.DefaultFolder = null;
        Folder.Text = "";
    }

    private void Reset(object sender, RoutedEventArgs args)
    {
        Selection = Draft.Defaults = new Choices();
        Appearance.SelectedIndex = 2;
        UseDefaults.IsChecked = false;
        ClearFolder(sender, args);
        RefreshPresets();
        Notice.Text = "Defaults restored. Your presets and history are unchanged.";
    }

    private void AddPreset(object sender, RoutedEventArgs args)
    {
        var name = PresetName.Text.Trim();
        if (name.Length == 0 || !Selection.Valid() || Draft.Presets.Count >= 20 ||
            Draft.Presets.Any(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase)))
        {
            Notice.Text = "Use valid settings and a unique name. You can keep up to 20 presets.";
            return;
        }
        Draft.Presets.Add(new(name, Selection));
        RefreshPresets();
        PresetName.Text = "";
        Notice.Text = "Preset added. Save to keep it.";
    }

    private void ApplyPreset(object sender, RoutedEventArgs args)
    {
        if (Saved.SelectedIndex < 0) return;
        var preset = Draft.Presets[Saved.SelectedIndex];
        Selection = preset.Options;
        RefreshPresets();
        Saved.SelectedItem = preset.Name;
        Notice.Text = $"Save to apply {preset.Name} to the queue.";
    }

    private void RemovePreset(object sender, RoutedEventArgs args)
    {
        if (Saved.SelectedIndex < 0) return;
        Draft.Presets.RemoveAt(Saved.SelectedIndex);
        RefreshPresets();
        Notice.Text = "Save to remove the preset.";
    }

    private void ClearHistory(object sender, RoutedEventArgs args)
    {
        Draft.History.Clear();
        RefreshHistory();
        Notice.Text = "Save to clear history. Videos will stay on disk.";
    }

    private void Commit(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        if (UseDefaults.IsChecked == true)
        {
            if (!Selection.Valid())
            {
                args.Cancel = true;
                Notice.Text = "Check the compression value before saving startup settings.";
                return;
            }
            Draft.Defaults = Selection;
        }
        Draft.RememberHistory = Remember.IsOn;
        if (path == null) return;
        try { Draft.Save(path); }
        catch (Exception)
        {
            args.Cancel = true;
            Notice.Text = "Could not save settings. Check available space and try again.";
        }
    }
}

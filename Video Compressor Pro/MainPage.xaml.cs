using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Storage.FileProperties;
using Video_Compressor_Pro.Services;
using Windows.Storage.Pickers;
using Windows.Storage;
using Windows.ApplicationModel.DataTransfer;

namespace Video_Compressor_Pro;

public sealed partial class MainPage : Page
{
    private Source? source;
    private CancellationTokenSource? active;
    private bool closing;
    private MainWindow window = null!;

    public MainPage()
    {
        InitializeComponent();
        Method.SelectionChanged += (_, _) =>
        {
            int index = Method.SelectedIndex;
            Rate.Header = Method.SelectedItem;
            Rate.Visibility = index >= 4 ? Visibility.Collapsed : Visibility.Visible;
            Retry.Visibility = index is 0 or >= 4 ? Visibility.Collapsed : Visibility.Visible;
            Rate.SmallChange = index switch { 0 => 100, 2 => 0.1, _ => 1 };
            Rate.Value = index switch { 0 => 2000, 1 => 25, 2 => 1, _ => 50 };
            UpdateEstimate();
        };
        foreach (var control in new[] { Resolution, Frames, Sound })
            control.SelectionChanged += (_, _) => UpdateEstimate();
        Appearance.SelectionChanged += (_, _) => ApplyTheme();
        Loaded += Probe;
        Rate.ValueChanged += (_, _) => UpdateEstimate();
    }

    private Preferences preferences = new();
    private string? statePath;

    private void ApplyTheme()
    {
        if (window?.Content is FrameworkElement root)
            root.RequestedTheme = Appearance.SelectedIndex switch
            {
                1 => ElementTheme.Light, 2 => ElementTheme.Dark, _ => ElementTheme.Default
            };
    }

    private Choices Capture() => new(Method.SelectedIndex, Rate.Value, Resolution.SelectedIndex,
        Frames.SelectedIndex, Sound.SelectedIndex, Hardware.IsChecked == true, Retry.IsChecked == true,
        PreferHevc.IsChecked == true);

    private void Restore(Choices choices)
    {
        Method.SelectedIndex = choices.Method;
        Rate.Value = choices.Value;
        Resolution.SelectedIndex = choices.Resolution;
        Frames.SelectedIndex = choices.Frames;
        Sound.SelectedIndex = choices.Sound;
        Hardware.IsChecked = choices.Hardware;
        Retry.IsChecked = choices.Retry;
        PreferHevc.IsChecked = choices.Hevc;
        UpdateEstimate();
    }

    private void RefreshLibrary()
    {
        Saved.ItemsSource = preferences.Presets.Select(x => x.Name).ToArray();
        Recent.ItemsSource = preferences.History.Select(x =>
            $"{x.When.LocalDateTime:g} · {(x.Hevc ? "HEVC" : "H.264")} · {Summary(x.Output, Savings.Compare(x.Original, x.Output))}").ToArray();
    }

    private void Persist()
    {
        if (statePath == null) return;
        try
        {
            preferences.Save(statePath);
            Notice.Text = "Local changes saved.";
        }
        catch (Exception) { Notice.Text = "Could not save locally. Changes remain in memory."; }
    }

    private void SaveDefaults(object sender, RoutedEventArgs args)
    {
        var choices = Capture();
        if (!choices.Valid()) { Notice.Text = "Check the compression value."; return; }
        preferences.Defaults = choices;
        preferences.Theme = Appearance.SelectedIndex;
        Persist();
    }

    private void AddPreset(object sender, RoutedEventArgs args)
    {
        var name = PresetName.Text.Trim();
        var choices = Capture();
        if (name.Length == 0 || !choices.Valid() || preferences.Presets.Count >= 20 ||
            preferences.Presets.Any(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase)))
        {
            Notice.Text = "Use valid settings and a unique preset name (up to 20 presets).";
            return;
        }
        preferences.Presets.Add(new(name, choices));
        RefreshLibrary();
        Saved.SelectedIndex = preferences.Presets.Count - 1;
        PresetName.Text = "";
        Persist();
    }

    private void ApplyPreset(object sender, RoutedEventArgs args)
    {
        if (Saved.SelectedIndex >= 0) Restore(preferences.Presets[Saved.SelectedIndex].Options);
    }

    private void RemovePreset(object sender, RoutedEventArgs args)
    {
        if (Saved.SelectedIndex < 0) return;
        preferences.Presets.RemoveAt(Saved.SelectedIndex);
        RefreshLibrary();
        Persist();
    }

    private void ClearHistory(object sender, RoutedEventArgs args)
    {
        preferences.History.Clear();
        RefreshLibrary();
        Persist();
    }

    private bool hevcAvailable;

    private async void Probe(object sender, RoutedEventArgs args)
    {
        Loaded -= Probe;
        try
        {
            var directory = Directory.CreateDirectory(Path.Combine(ApplicationData.Current.LocalFolder.Path, "Preferences"));
            var file = Path.Combine(directory.FullName, "state-v1.json");
            preferences = Preferences.Load(file);
            statePath = file;
            Appearance.SelectedIndex = preferences.Theme;
            ApplyTheme();
            Restore(preferences.Defaults);
            RefreshLibrary();
        }
        catch (Exception)
        {
            statePath = null;
            Notice.Text = "Local settings unavailable. Changes will last only for this session.";
        }
        hevcAvailable = await EncodingOptions.SupportsHevc();
        PreferHevc.IsEnabled = hevcAvailable;
        CodecNote.Text = hevcAvailable
            ? "MP4 uses H.264 unless HEVC is selected. If HEVC setup or validation fails, H.264 is used."
            : "HEVC encoder and decoder not confirmed. Using H.264.";
    }

    private static string Bitrate(uint bits) => bits > 0 ? $"{bits / 1000d:N1} kbps" : "rate unavailable";
    private static string Codec(string? subtype) => string.IsNullOrWhiteSpace(subtype) ? "codec unavailable" : subtype;
    private static string Size(long bytes) => bytes > 0 ? $"{bytes:N0} bytes" : "size unavailable";

    private static string Summary(long bytes, Savings? savings) =>
        Size(bytes) + (savings is not { } delta ? " · savings unavailable" :
            $" · {Math.Abs(delta.Bytes):N0} bytes ({Math.Abs(delta.Percent):N1}%) {(delta.Bytes < 0 ? "larger" : "saved")}");

    private Plan? SelectedPlan() => source == null ? null : PlanFor(source);
    private EncodingOptions OptionsFor(Source item) => new(
        Resolution.SelectedIndex switch { 1 => 480u, 2 => 720u, 3 => 1080u, 4 => 2160u, _ => 0u },
        Frames.SelectedIndex switch { 1 => 24u, 2 => 30u, 3 => 60u, _ => 0u },
        !item.HasAudio ? 0u : Sound.SelectedIndex switch { 1 => 96000u, 2 => 192000u, 3 => 0u, _ => 128000u },
        PreferHevc.IsChecked == true && hevcAvailable);

    private Plan? PlanFor(Source item)
    {
        var options = OptionsFor(item);
        var (width, height) = options.Fit(item.Video.Width, item.Video.Height);
        var mode = (Mode)Method.SelectedIndex;
        var plan = Method.SelectedIndex >= 4
            ? Plan.Preset(mode, width, height, options.Limit(item.Fps), item.Video.Bitrate)
            : Plan.Create(mode, Rate.Value, item.Bytes, item.Duration, item.HasAudio, Retry.IsChecked == true, options.Audio);
        return plan == null ? null : plan with { Options = options };
    }

    private void UpdateEstimate()
    {
        Warnings.Text = Prediction.Text = "";
        if (source == null) return;
        var plan = SelectedPlan();
        var options = OptionsFor(source);
        var (width, height) = options.Fit(source.Video.Width, source.Video.Height);
        var estimate = plan == null ? null : Estimate.Calculate(source.Duration, source.Bytes, plan.Rate,
            source.HasAudio, source.Video.Bitrate, width, height, options.Limit(source.Fps), options.Audio);
        Start.IsEnabled = Open.IsEnabled && (plan != null || inputs.Any(item => PlanFor(item) != null));
        if (estimate == null || plan == null)
        {
            Prediction.Text = "Invalid value or too little space for audio, MP4 overhead and video.";
            return;
        }
        var expected = estimate.Bytes + plan.Reserve;
        Prediction.Text = (plan.Target > 0 ? $"Approximate target {Size(plan.Target)} · {plan.Rate:N0} kbps video\n" : $"{plan.Rate:N0} kbps video\n") +
            $"Original {Size(source.Bytes)} → Estimated output · " + Summary(expected, Savings.Compare(source.Bytes, expected)) +
            $"\n{width} × {height} · {options.Limit(source.Fps):0.##} fps · {options.Audio / 1000} kbps audio\nBased on requested rates. Encoder variation and MP4 overhead can change the result.";
        var messages = new List<string>();
        if (plan.Target > 0 && source.Bytes > 0 && source.Bytes <= plan.Target)
            messages.Add("The original already fits this target. Re-encoding may reduce quality.");
        if (source.Bytes > 0 && expected >= source.Bytes) messages.Add("The output may be as large as the source or larger.");
        if (estimate.Excessive) messages.Add("This bitrate may cause visible quality loss.");
        if (estimate.LowSourceRate) messages.Add("The source rate is low for its resolution and frame rate. It may already be heavily compressed.");
        Warnings.Text = string.Join("\n", messages);
    }

    private async Task DisplayAsync(Source item)
    {
        var video = item.Video;
        var audio = item.Audio is { } a ? $"{Codec(a.Subtype)} · {Bitrate(a.Bitrate)}" : "No audio detected";
        var fps = item.Fps > 0 ? $"{item.Fps:0.###} fps" : "frame rate unavailable";
        Details.Text = $"{item.File.Name} · {Size(item.Bytes)} · {item.Duration:g}\n" +
            $"{video.Width} × {video.Height} stored · Orientation: {item.Orientation} · {fps}\n" +
            $"Video: {Codec(video.Subtype)} · {Bitrate(video.Bitrate)}\nAudio: {audio}";
        UpdateEstimate();
        try
        {
            using var thumbnail = await item.ThumbnailAsync();
            if (thumbnail?.Type == ThumbnailType.Image)
            {
                var bitmap = new BitmapImage { DecodePixelWidth = 240 };
                await bitmap.SetSourceAsync(thumbnail);
                Preview.Source = bitmap;
                return;
            }
        }
        catch (Exception) { /* Preview failure does not invalidate the video. */ }
        Status.Text = "Preview unavailable.";
    }

    internal void Attach(MainWindow owner)
    {
        window = owner;
        owner.AppWindow.Closing += (_, args) =>
        {
            if (active == null) return;
            args.Cancel = true;
            closing = true;
            Cancel();
        };
    }

    private void Prepare(object picker)
    {
        WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(window));
        LockInputs();
    }

    private void LockInputs()
    {
        Library.IsEnabled = Advanced.IsEnabled = Method.IsEnabled = Retry.IsEnabled = Open.IsEnabled = Start.IsEnabled = Rate.IsEnabled = Hardware.IsEnabled = false;
        Bar.Value = Overall.Value = 0;
        Status.Text = "";
    }

    private void Finish()
    {
        active?.Dispose();
        active = null;
        Stop.IsEnabled = false;
        Library.IsEnabled = Advanced.IsEnabled = Method.IsEnabled = Retry.IsEnabled = Open.IsEnabled = Rate.IsEnabled = Hardware.IsEnabled = true;
        Start.IsEnabled = inputs.Any(item => PlanFor(item) != null);
        if (closing) window.Close();
    }

    private async void Choose(object sender, RoutedEventArgs args)
    {
        try
        {
            var picker = new FileOpenPicker();
            foreach (var ext in new[] { ".mp4", ".mov", ".m4v", ".avi", ".wmv", ".mkv", ".webm" })
                picker.FileTypeFilter.Add(ext);
            Prepare(picker);
            await Import(await picker.PickMultipleFilesAsync());
        }
        catch (Exception) { Status.Text = "Could not open the picker or video."; }
        finally { Finish(); }
    }

    private void DragFiles(object sender, DragEventArgs args)
    {
        args.AcceptedOperation = Open.IsEnabled && args.DataView.Contains(StandardDataFormats.StorageItems)
            ? DataPackageOperation.Copy : DataPackageOperation.None;
    }

    private async void DropFiles(object sender, DragEventArgs args)
    {
        if (!Open.IsEnabled || !args.DataView.Contains(StandardDataFormats.StorageItems)) return;
        var deferral = args.GetDeferral();
        LockInputs();
        try
        {
            var items = await args.DataView.GetStorageItemsAsync();
            await Import(items.OfType<StorageFile>());
        }
        catch (Exception) { Status.Text = "Cannot read the dropped file."; }
        finally { deferral.Complete(); Finish(); }
    }

    private readonly List<Source> inputs = [];
    private Batch? batch;

    private async Task Import(IEnumerable<StorageFile> files)
    {
        var selection = files.ToArray();
        if (selection.Length == 0) return;
        inputs.Clear();
        Results.Items.Clear();
        source = null;
        Preview.Source = null;
        Actual.Text = "";
        UpdateEstimate();
        var job = active = new CancellationTokenSource();
        Stop.IsEnabled = true;
        foreach (var file in selection)
        {
            Details.Text = $"Reading {file.Name}…";
            try { inputs.Add(await Source.ReadAsync(file, job.Token)); }
            catch (Exception) when (!job.IsCancellationRequested)
            {
                Results.Items.Add($"{file.Name} · unsupported or inaccessible");
            }
            catch (Exception) { break; }
            if (job.IsCancellationRequested) break;
        }
        source = inputs.FirstOrDefault();
        Details.Text = "No readable video selected.";
        if (source != null) await DisplayAsync(source);
        DropHint.Text = $"{inputs.Count} ready · preview shows the first video";
        if (job.IsCancellationRequested) Status.Text = "Import stopped.";
    }

    private void TogglePause(object sender, RoutedEventArgs args)
    {
        batch?.Toggle();
        Pause.Content = batch?.PauseRequested == true ? "Resume" : "Pause after current";
    }

    private async void Encode(object sender, RoutedEventArgs args)
    {
        if (active != null || inputs.Count == 0) return;
        try
        {
            var picker = new FolderPicker();
            picker.FileTypeFilter.Add("*");
            Prepare(picker);
            var folder = await picker.PickSingleFolderAsync();
            if (folder == null) return;
            Actual.Text = "";
            Results.Items.Clear();
            var job = active = new CancellationTokenSource();
            batch = new Batch();
            Pause.IsEnabled = inputs.Count > 1;
            Stop.IsEnabled = true;
            Overall.Value = 0;
            int current = -1;
            var failed = await batch.RunAsync(inputs.Count, async i =>
            {
                current = i;
                Bar.Value = 0;
                var item = inputs[i];
                Status.Text = $"{i + 1} of {inputs.Count} · {item.File.Name}";
                var plan = PlanFor(item) ?? throw new ArgumentOutOfRangeException();
                int lastPercent = -1;
                var progress = new Progress<double>(value =>
                {
                    if (active != job || current != i || !double.IsFinite(value)) return;
                    var percent = (int)Math.Clamp(value, 0, 100);
                    if (percent == lastPercent && value >= 0) return;
                    lastPercent = percent;
                    if (value < 0) Status.Text = "Over target. Retrying once from the original…";
                    Bar.Value = percent;
                    Overall.Value = Math.Max(Overall.Value, (i * 100 + Bar.Value) / inputs.Count);
                });
                var output = await Compression.RunAsync(item, folder, plan, Hardware.IsChecked == true, progress, job.Token);
                Bar.Value = 100;
                Actual.Text = $"{item.File.Name} · Original {Size(item.Bytes)} → Measured output at {output.Used.Rate:N0} kbps requested · " +
                    Summary(output.Bytes, Savings.Compare(item.Bytes, output.Bytes));
                if (plan.Target > 0)
                    Actual.Text += $"\nTarget deviation {plan.Deviation(output.Bytes):+0.00;-0.00;0}%";
                var codec = output.Used.Options?.Hevc == true ? "HEVC" : plan.Options?.Hevc == true ? "H.264 fallback" : "H.264";
                if (item.Bytes > 0)
                {
                    preferences.Record(new(DateTimeOffset.Now, item.Bytes, output.Bytes, output.Used.Options?.Hevc == true));
                    Persist();
                }
                var variance = plan.Target > 0 ? $" · {plan.Deviation(output.Bytes):+0.00;-0.00;0}% vs target" : "";
                Results.Items.Add($"{output.File.Name} · {codec} · {Summary(output.Bytes, Savings.Compare(item.Bytes, output.Bytes))}{variance}");
            }, (i, error) =>
            {
                current = -1;
                Overall.Value = (i + 1) * 100d / inputs.Count;
                if (error == null) return;
                var reason = error switch
                {
                    ArgumentOutOfRangeException => "Invalid settings or insufficient target budget",
                    NotSupportedException => "Unsupported codec or settings",
                    _ => "Check input, disk space and permissions"
                };
                Results.Items.Add($"{inputs[i].File.Name} · Failed · {reason}");
            }, () => Status.Text = "Paused. Resume to process remaining videos.", job.Token);
            Status.Text = $"{inputs.Count - failed} saved · {failed} failed · {folder.Path}";
        }
        catch (Exception) when (active?.IsCancellationRequested == true) { Status.Text = "Cancelled. Completed outputs kept."; }
        catch (Exception) { Status.Text = "Could not finish. Check destination permissions and disk space."; }
        finally
        {
            RefreshLibrary();
            batch = null;
            Pause.IsEnabled = false;
            Pause.Content = "Pause after current";
            Finish();
        }
    }

    private void Cancel(object? sender = null, RoutedEventArgs? args = null)
    {
        Stop.IsEnabled = false;
        Status.Text = "Cancelling…";
        active?.Cancel();
    }
}

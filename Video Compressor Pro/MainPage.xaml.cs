using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using System.Runtime.InteropServices;
using Video_Compressor_Pro.Services;
using Windows.Storage.Pickers;
using Windows.Storage;
using Windows.ApplicationModel.DataTransfer;

namespace Video_Compressor_Pro;

public sealed partial class MainPage : Page
{
    private CancellationTokenSource? active;
    private bool closing;
    private MainWindow window = null!;

    public MainPage()
    {
        InitializeComponent();
        Method.SelectionChanged += (_, _) =>
        {
            int index = Method.SelectedIndex;
            Target.IsChecked = index is 1 or 2;
            if (index is not (1 or 2)) previousMethod = index;
            Rate.Header = Method.SelectedItem;
            Rate.Visibility = index >= 4 ? Visibility.Collapsed : Visibility.Visible;
            Retry.Visibility = index is 0 or >= 4 ? Visibility.Collapsed : Visibility.Visible;
            Rate.SmallChange = index switch { 0 => 100, 2 => 0.1, _ => 1 };
            Rate.Value = index switch { 0 => 2000, 1 => 25, 2 => 1, _ => 50 };
            UpdateEstimate();
        };
        Resolution.SelectionChanged += (_, _) =>
        {
            Dimensions.IsChecked = Resolution.SelectedIndex > 0;
            Resolution.Visibility = Visible(Resolution.SelectedIndex > 0);
        };
        foreach (var control in new[] { Resolution, Frames, Sound })
            control.SelectionChanged += (_, _) => UpdateEstimate();

        Loaded += Probe;
        ActualThemeChanged += (_, _) => RefreshColors();
        Retry.Click += (_, _) => UpdateEstimate();
        SetFolder(null);
        Refresh();
        Rate.ValueChanged += (_, _) => UpdateEstimate();
    }

    private Preferences preferences = new();
    private string? statePath;

    private void ApplyTheme(int theme)
    {
        if (window?.Content is FrameworkElement root)
            root.RequestedTheme = theme switch
            {
                1 => ElementTheme.Light, 2 => ElementTheme.Dark, _ => ElementTheme.Default
            };
        RefreshColors();
    }

    private Choices Capture() => new(Method.SelectedIndex, Rate.Value, Resolution.SelectedIndex,
        Frames.SelectedIndex, Sound.SelectedIndex, Hardware.IsOn, Retry.IsChecked == true,
        PreferHevc.IsChecked == true);

    private void Restore(Choices choices)
    {
        Method.SelectedIndex = choices.Method;
        Rate.Value = choices.Value;
        Resolution.SelectedIndex = choices.Resolution;
        Frames.SelectedIndex = choices.Frames;
        Sound.SelectedIndex = choices.Sound;
        Hardware.IsOn = choices.Hardware;
        Retry.IsChecked = choices.Retry;
        PreferHevc.IsChecked = choices.Hevc;
        UpdateEstimate();
    }

    private void Persist()
    {
        if (statePath == null) return;
        try { preferences.Save(statePath); }
        catch (Exception) { Message("Could not save history. Changes remain in memory."); }
    }

    private int previousMethod = 5;

    private void ToggleTarget(object sender, RoutedEventArgs args) =>
        Method.SelectedIndex = Target.IsChecked == true ? 1 : previousMethod;

    private void ToggleDimensions(object sender, RoutedEventArgs args) =>
        Resolution.SelectedIndex = Dimensions.IsChecked == true ? 2 : 0;

    private bool hevcAvailable;

    private async void Probe(object sender, RoutedEventArgs args)
    {
        Loaded -= Probe;
        try
        {
            string root;
            try { root = ApplicationData.Current.LocalFolder.Path; }
            catch (Exception)
            {
                root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VideoCompressorPro");
            }
            var directory = Directory.CreateDirectory(Path.Combine(root, "Preferences"));
            var file = Path.Combine(directory.FullName, "state-v1.json");
            preferences = File.Exists(file) ? Preferences.Load(file) : new Preferences { Theme = 2 };
            statePath = file;
            ApplyTheme(preferences.Theme);
            SetFolder(null);
            Restore(preferences.Defaults);
        }
        catch (Exception)
        {
            statePath = null;
            ApplyTheme(2);
            Message("Local settings unavailable. Changes will last only for this session.");
        }
        Refresh();
        hevcAvailable = await EncodingOptions.SupportsHevc();
        PreferHevc.IsEnabled = hevcAvailable;
        CodecNote.Text = hevcAvailable
            ? "MP4 uses H.264 unless HEVC is selected. If HEVC setup or validation fails, H.264 is used."
            : "HEVC encoder and decoder not confirmed. Using H.264.";
    }

    internal static string Size(decimal bytes) => bytes switch
    {
        >= 1_000_000_000 => $"{bytes / 1_000_000_000:0.##} GB",
        >= 1_000_000 => $"{bytes / 1_000_000:0.##} MB",
        >= 1000 => $"{bytes / 1000:0.##} KB",
        _ => $"{bytes:0} B"
    };

    private static string Summary(long bytes, Savings? savings) =>
        Size(bytes) + (savings is not { } d ? "" : $" · {Math.Abs(d.Percent):0.#}% {(d.Bytes < 0 ? "larger" : "saved")}");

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

    private readonly List<VideoRow> queue = [];
    private readonly List<VideoRow> finished = [];
    private Batch? batch;
    private StorageFolder? destination;
    private StorageFolder? lastFolder;
    private bool inspectingFinished, busy;
    private bool Running => batch != null;
    private static Visibility Visible(bool yes) => yes ? Visibility.Visible : Visibility.Collapsed;

    private void ResizeList(object sender, SizeChangedEventArgs args) =>
        ColumnHeaders.Visibility = Visible(args.NewSize.Width >= VideoRow.ColumnThreshold);

    private void ResizeLayout(object sender, SizeChangedEventArgs args)
    {
        var width = args.NewSize.Width;
        bool narrow = width < 790;
        bool compact = width < 735;
        var column = narrow ? 0 : 1;
        Grid.SetColumn(Panel, column);
        Grid.SetRow(Panel, column == 0 ? 1 : 0);
        Grid.SetColumnSpan(Left, narrow ? 2 : 1);
        Grid.SetColumnSpan(Panel, narrow ? 2 : 1);
        RightWidth.Width = new GridLength(narrow ? 0 : Math.Clamp(width * 0.30, 352, 400));
        Lower.Height = narrow ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        Workspace.RowSpacing = narrow ? 10 : 0;
        Grid.SetColumn(Tabs, compact ? 0 : 1);
        Grid.SetRow(Tabs, compact ? 1 : 0);
        Grid.SetColumnSpan(Tabs, compact ? 3 : 1);
        AddText.Visibility = FolderText.Visibility = Visible(width >= 990);
        Heading.FontSize = width < 470 ? 16 : 22;
        Actions.Spacing = width < 470 ? 4 : 8;
        Header.ColumnSpacing = width < 470 ? 4 : 22;
        Layout.Padding = width < 550 ? new Thickness(10) : new Thickness(20, 6, 20, 20);
        Panel.Padding = width < 550 ? new Thickness(10) : new Thickness(18);
    }

    private void RefreshColors()
    {
        if (QueueTab == null || Method == null) return;
        void Color(Control control, bool chosen)
        {
            control.Foreground = chosen ? Heading.Foreground : TotalLabel.Foreground;
            control.FontWeight = chosen ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal;
        }
        Color(QueueTab, !inspectingFinished);
        Color(FinishedTab, inspectingFinished);
        var titles = new[] { GoodTitle, BetterTitle, BestTitle };
        for (int i = 0; i < titles.Length; i++)
        {
            if (Method.SelectedIndex == i + 4)
                titles[i].Foreground = Heading.Foreground;
            else titles[i].ClearValue(TextBlock.ForegroundProperty);
        }
    }

    private void QualityClick(object sender, RoutedEventArgs args)
    {
        Method.SelectedIndex = int.Parse((string)((Button)sender).Tag);
        UpdateEstimate();
    }

    private async void SettingsClick(object sender, RoutedEventArgs args)
    {
        if (busy) return;
        SettingsButton.IsEnabled = false;
        try
        {
            var dialog = new SettingsDialog(window, preferences, Capture(), statePath, ApplyTheme);
            if (await dialog.ShowAsync() == ContentDialogResult.Primary)
            {
                if (preferences.DefaultFolder != dialog.Draft.DefaultFolder) destination = null;
                preferences = dialog.Draft;
                SetFolder(destination);
                Restore(dialog.Selection);
                Message(statePath == null ? "Settings applied for this session only." : "");
            }
        }
        catch (Exception) { Message("Could not open or apply settings."); }
        finally
        {
            ApplyTheme(preferences.Theme);
            SettingsButton.IsEnabled = !busy;
            Refresh();
        }
    }

    private void ShowQueue(object sender, RoutedEventArgs args) { inspectingFinished = false; Refresh(); }
    private void ShowFinished(object sender, RoutedEventArgs args) { inspectingFinished = true; Refresh(); }

    private void RemoveRow(VideoRow row)
    {
        if (busy || !(inspectingFinished ? finished : queue).Remove(row)) return;
        Cards.Items.Remove(row);
        Message("");
        Refresh();
    }

    private void ClearRows(object sender, RoutedEventArgs args)
    {
        if (busy) return;
        (inspectingFinished ? finished : queue).Clear();
        Message("");
        Refresh();
    }

    private void Message(string message)
    {
        Status.Text = message;
        Status.Visibility = Visible(message.Length > 0);
    }

    private void Refresh()
    {
        bool done = inspectingFinished && !Running;
        bool configure = !done && !Running;
        var rows = inspectingFinished ? finished : queue;
        ClearList.Content = inspectingFinished ? "Clear finished" : "Clear queue";
        QueueTab.Content = queue.Count == 0 && finished.Count == 0 ? "Queue" : $"Queue ({queue.Count})";
        FinishedTab.Content = $"Finished ({finished.Count})";
        QueueLine.Visibility = Visible(!inspectingFinished);
        FinishedLine.Visibility = Visible(inspectingFinished);
        RefreshColors();
        Empty.Visibility = Visible(!inspectingFinished && rows.Count == 0);
        NoResults.Visibility = Visible(inspectingFinished && rows.Count == 0);
        Cards.Visibility = ListFooter.Visibility = Visible(rows.Count > 0);
        Left.VerticalAlignment = rows.Count > 0 ? VerticalAlignment.Top : VerticalAlignment.Stretch;
        if (Cards.Items.Count != rows.Count || rows.Where((row, i) => !ReferenceEquals(Cards.Items[i], row)).Any())
        {
            Cards.Items.Clear();
            foreach (var row in rows) Cards.Items.Add(row);
        }
        foreach (var row in rows) row.CanRemove = !busy;
        CountText.Text = inspectingFinished ? $"{rows.Count} compressed" :
            $"{rows.Count} video{(rows.Count == 1 ? "" : "s")} · {Size(rows.Sum(x => (decimal)x.Item.Bytes))} total";
        Open.IsEnabled = Empty.IsHitTestVisible = ClearList.IsEnabled = BrowseButton.IsEnabled = !busy;
        Setup.Visibility = Visible(configure);
        Setup.IsHitTestVisible = SettingsButton.IsEnabled = !busy;
        EmptyActions.IsHitTestVisible = !busy;
        Destination.Visibility = Visible(configure);
        Start.Visibility = Visible(configure && !busy);
        Stop.Visibility = Visible(active != null);
        Pause.Visibility = Visible(Running && batchCount > 1);
        Activity.Visibility = Visible(Running);
        DoneTitle.Visibility = Visible(done && finished.Count > 0);
        ShowOutput.Visibility = Visible(done && finished.Count > 0);
        More.Visibility = Visible(done);
        More.IsEnabled = !busy;
        Warnings.Visibility = SkipGrowth.Visibility = Visibility.Collapsed;
        if (Running) RunningTotals();
        else if (done) MeasuredTotals(finished, "Total saved");
        else UpdateEstimate();
    }

    private static long? Predict(Source source, Plan? plan, out Estimate? estimate)
    {
        estimate = null;
        if (plan?.Options is not { } options) return null;
        var (width, height) = options.Fit(source.Video.Width, source.Video.Height);
        estimate = Estimate.Calculate(source.Duration, source.Bytes, plan.Rate, source.HasAudio,
            source.Video.Bitrate, width, height, options.Limit(source.Fps), options.Audio);
        return estimate?.Bytes + plan.Reserve;
    }

    private void SkipGrowthClick(object sender, RoutedEventArgs args) => UpdateEstimate();

    private int batchCount;

    private void UpdateEstimate()
    {
        if (Running || inspectingFinished || Start == null) return;
        BestRing.Visibility = Visible(Method.SelectedIndex == 6);
        BetterRing.Visibility = Visible(Method.SelectedIndex == 5);
        GoodRing.Visibility = Visible(Method.SelectedIndex == 4);
        RefreshColors();
        SettingsNote.Text = Method.SelectedIndex < 4
            ? $"Advanced settings · {Rate.Value:0.###} {Method.SelectedIndex switch { 0 => "kbps", 1 => "MB", 2 => "GB", _ => "%" }}"
            : "Advanced settings";
        decimal original = 0, expected = 0;
        int unlikely = 0;
        int valid = 0;
        bool excessive = false, low = false, fits = false;
        foreach (var row in queue)
        {
            var plan = PlanFor(row.Item);
            var bytes = Predict(row.Item, plan, out var estimate);
            row.Ready(bytes, false);
            if (bytes == null || estimate == null) continue;
            if (Savings.NoReduction(row.Item.Bytes, bytes))
            {
                unlikely++;
                if (SkipGrowth.IsChecked == true) continue;
            }
            valid++;
            original += row.Item.Bytes;
            expected += bytes.Value;
            excessive |= estimate.Excessive;
            low |= estimate.LowSourceRate;

            fits |= plan!.Target > 0 && plan.Target >= row.Item.Bytes;
        }
        SkipGrowth.Visibility = Visible(unlikely > 0);
        if (unlikely == 0) SkipGrowth.IsChecked = false;
        int skipped = SkipGrowth.IsChecked == true ? unlikely : 0;
        Start.IsEnabled = !busy && valid > 0;
        Start.Content = valid == 0 ? "Start compressing" : $"Start compressing {valid} video{(valid == 1 ? "" : "s")}";
        TotalLabel.Text = expected > original ? "Estimated size increase" :
            queue.Count == 0 ? "Total saving" : "Estimated total saving";
        Increase.Visibility = Visible(original > 0 && expected > original);
        TotalValue.Visibility = Visible(original > 0 && expected <= original);
        Increase.Text = TotalValue.Text = original == 0 ? "" : $"{Math.Abs(original - expected) * 100 / original:0.#}%{(expected > original ? " larger" : "")}";
        TotalDetail.Text = valid == 0 ? (queue.Count == 0 ? "Add videos to see your estimate" : skipped > 0 ? "No videos selected for compression" : "No valid estimates") :
            $"{Size(original)} → about {Size(expected)} · {valid} video{(valid == 1 ? "" : "s")}";
        var warnings = new List<string>();
        int invalid = queue.Count - valid - skipped;
        if (invalid > 0) warnings.Add($"{invalid} invalid targets will be skipped.");
        if (fits) warnings.Add("Some originals already fit.");
        if (unlikely > 0) warnings.Add(skipped > 0
            ? $"{skipped} will stay queued. Uncheck to compress anyway."
            : $"{unlikely} of {queue.Count} may be the same size or larger. You can compress anyway.");
        if (low) warnings.Add("Some sources may already be heavily compressed.");
        if (excessive) warnings.Add("Low bitrate may reduce quality.");
        Warnings.Text = string.Join(" ", warnings);
        Warnings.Visibility = Visible(warnings.Count > 0);
    }

    private void MeasuredTotals(IEnumerable<VideoRow> items, string label)
    {
        decimal before = 0, after = 0;
        int count = 0;
        foreach (var row in items)
        {
            if (row.Result == null) continue;
            before += row.Item.Bytes;
            after += row.Result.Bytes;
            count++;
        }
        TotalLabel.Text = after > before ? "Total increase" : label;
        Increase.Visibility = Visible(after > before);
        TotalValue.Visibility = Visible(after <= before);
        Increase.Text = TotalValue.Text = Size(Math.Abs(before - after));
        TotalDetail.Text = before == 0 ? "No completed videos" :
            $"{Size(before)} → {Size(after)} · {Math.Abs(before - after) * 100 / before:0.#}% {(after > before ? "larger" : "smaller")}";
        if (Running && !inspectingFinished) CountText.Text = $"{count} of {batchCount} done";
    }

    private void RunningTotals() => MeasuredTotals(queue, "Saved so far");


    [DllImport("shell32.dll")]
    private static extern int SHGetKnownFolderPath(in Guid id, uint flags, IntPtr token, out IntPtr path);

    private static string Downloads()
    {
        var id = new Guid("374DE290-123F-4565-9164-39C4925E467B");
        int result = SHGetKnownFolderPath(in id, 0, IntPtr.Zero, out var path);
        try { return result == 0 ? Marshal.PtrToStringUni(path)! : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"); }
        finally { Marshal.FreeCoTaskMem(path); }
    }

    private void SetFolder(StorageFolder? folder)
    {
        destination = folder;
        FolderPath.Text = folder?.Path ?? preferences.DefaultFolder ?? Path.Combine(Downloads(), "Compressed");
        ToolTipService.SetToolTip(FolderPath, FolderPath.Text);
    }

    private async Task<StorageFolder> ResolveFolder()
    {
        if (destination != null) return destination;
        if (preferences.DefaultFolder is { } path) return await StorageFolder.GetFolderFromPathAsync(path);
        var root = await StorageFolder.GetFolderFromPathAsync(Downloads());
        return await root.CreateFolderAsync("Compressed", CreationCollisionOption.OpenIfExists);
    }

    private async void LaunchFolder(object sender, RoutedEventArgs args)
    {
        try
        {
            var folder = inspectingFinished && lastFolder != null ? lastFolder : await ResolveFolder();
            if (!await Windows.System.Launcher.LaunchFolderAsync(folder)) Message("Could not open output folder.");
        }
        catch (Exception) { Message("Output folder unavailable. Choose another location with Browse."); }
    }

    private void InitializePicker(object picker) =>
        WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(window));

    private async Task PickDirectory(bool import)
    {
        if (busy) return;
        busy = true;
        Refresh();
        try
        {
            var picker = new FolderPicker();
            picker.FileTypeFilter.Add("*");
            InitializePicker(picker);
            var folder = await picker.PickSingleFolderAsync();
            if (folder == null) return;
            if (import) await Import(new IStorageItem[] { folder });
            else { SetFolder(folder); Message(""); }
        }
        catch (Exception) { Message("Cannot access this folder."); }
        finally { Finish(); }
    }

    private async void Browse(object sender, RoutedEventArgs args) => await PickDirectory(false);
    private async void ChooseFolder(object sender, RoutedEventArgs args) => await PickDirectory(true);
    private static readonly string[] Formats = [".mp4", ".mov", ".m4v", ".avi", ".wmv", ".mkv", ".webm"];

    private void PickFromIcon(object sender, Microsoft.UI.Xaml.Input.TappedRoutedEventArgs args) =>
        Choose(sender, new RoutedEventArgs());

    private async void Choose(object sender, RoutedEventArgs args)
    {
        if (busy) return;
        busy = true;
        Refresh();
        try
        {
            var picker = new FileOpenPicker();
            foreach (var ext in Formats) picker.FileTypeFilter.Add(ext);
            InitializePicker(picker);
            await Import(await picker.PickMultipleFilesAsync());
        }
        catch (Exception) { Message("Could not open the picker or video."); }
        finally { Finish(); }
    }

    private void DragFiles(object sender, DragEventArgs args)
    {
        args.AcceptedOperation = !busy && args.DataView.Contains(StandardDataFormats.StorageItems)
            ? DataPackageOperation.Copy : DataPackageOperation.None;
    }

    private async void DropFiles(object sender, DragEventArgs args)
    {
        if (busy || !args.DataView.Contains(StandardDataFormats.StorageItems)) return;
        var deferral = args.GetDeferral();
        busy = true;
        try { await Import(await args.DataView.GetStorageItemsAsync()); }
        catch (Exception) { Message("Could not read the dropped items."); }
        finally { deferral.Complete(); Finish(); }
    }

    private async Task Import(IReadOnlyList<IStorageItem> items)
    {
        if (items.Count == 0) return;
        var job = active = new CancellationTokenSource();
        inspectingFinished = false;
        Refresh();
        var known = new HashSet<string>(queue.Select(x => x.Item.File.Path), StringComparer.OrdinalIgnoreCase);
        int skipped = 0, added = 0;
        async Task Add(StorageFile file)
        {
            if (!known.Add(file.Path)) { skipped++; return; }
            try
            {
                var source = await Source.ReadAsync(file, job.Token);
                queue.Add(new VideoRow(source, RemoveRow) { CanRemove = false });
                added++;
                if (added % 8 == 0) Message($"Reading videos… {added} added");
            }
            catch (Exception) when (!job.IsCancellationRequested) { skipped++; }
        }
        Message("Reading videos…");
        try
        {
            foreach (var item in items)
            {
                job.Token.ThrowIfCancellationRequested();
                if (item is StorageFile file) await Add(file);
                else if (item is StorageFolder folder)
                {
                    foreach (var entry in await folder.GetFilesAsync().AsTask(job.Token))
                    {
                        job.Token.ThrowIfCancellationRequested();
                        if (Formats.Contains(entry.FileType, StringComparer.OrdinalIgnoreCase)) await Add(entry);
                    }
                }
            }
            Message(skipped > 0 ? $"{added} added · {skipped} duplicate or unreadable" :
                added == 0 ? "No supported videos in this folder." : "");
        }
        catch (Exception) when (job.IsCancellationRequested) { Message("Import cancelled."); }
    }

    private readonly System.Diagnostics.Stopwatch elapsed = new();

    private void ReportOverall()
    {
        double progress = Overall.Value;
        Percent.Text = $"Overall {progress:0}%";
        if (progress is < 3 or >= 99 || elapsed.Elapsed.TotalSeconds < 3) return;
        var left = TimeSpan.FromSeconds(elapsed.Elapsed.TotalSeconds * (100 - progress) / progress);
        Percent.Text += $" · about {(int)left.TotalMinutes:00}:{left.Seconds:00} left";
    }

    private void TogglePause(object sender, RoutedEventArgs args)
    {
        batch?.Toggle();
        Pause.Content = batch?.PauseRequested == true ? "Resume queue" : "Pause after current";
    }

    private void Finish()
    {
        active?.Dispose();
        active = null;
        busy = false;
        Stop.IsEnabled = true;
        Pause.Content = "Pause after current";
        Refresh();
        if (closing) window.Close();
    }

    private void Cancel(object? sender = null, RoutedEventArgs? args = null)
    {
        Stop.IsEnabled = false;
        Message("Cancelling…");
        active?.Cancel();
    }

    private async void Encode(object sender, RoutedEventArgs args)
    {
        if (busy || inspectingFinished) return;
        var jobs = queue.Where(row => row.Expected.HasValue &&
            !(SkipGrowth.IsChecked == true && Savings.NoReduction(row.Item.Bytes, row.Expected))).ToList();
        if (jobs.Count == 0) return;
        batchCount = jobs.Count;
        busy = true;
        inspectingFinished = false;
        var job = active = new CancellationTokenSource();
        batch = new Batch();
        int index = -1;
        Overall.Value = 0;
        Percent.Text = "Overall 0%";
        Stage.Text = "Preparing…";
        Message("");
        foreach (var row in jobs)
        {
            row.Failure = null;
            row.Ready(row.Expected, true);
        }
        Refresh();
        try
        {
            var folder = await ResolveFolder();
            elapsed.Restart();
            int failures = await batch.RunAsync(jobs.Count, async i =>
            {
                elapsed.Start();
                index = i;
                var row = jobs[i];
                var item = row.Item;
                Stage.Text = $"Compressing {i + 1} of {jobs.Count}";
                if (!inspectingFinished) Cards.ScrollIntoView(row);
                row.Report(0);
                var plan = PlanFor(item) ?? throw new ArgumentOutOfRangeException();
                int last = -1;
                var progress = new Progress<double>(value =>
                {
                    if (active != job || index != i || !double.IsFinite(value)) return;
                    int percent = (int)Math.Clamp(value, 0, 100);
                    if (last == percent && value >= 0) return;
                    last = percent;
                    if (value < 0) Stage.Text = $"Retrying {i + 1} of {jobs.Count}";
                    row.Report(percent);
                    Overall.Value = Math.Max(Overall.Value, (i * 100 + percent) / (double)jobs.Count);
                    ReportOverall();
                });
                var output = await Compression.RunAsync(item, folder, plan, Hardware.IsOn, progress, job.Token);
                var codec = output.Used.Options?.Hevc == true ? "HEVC" : plan.Options?.Hevc == true ? "H.264 fallback" : "H.264";
                var deviation = plan.Target > 0 ? $" · {plan.Deviation(output.Bytes):+0.00;-0.00;0}% vs target" : "";
                row.Complete(output, codec, deviation);
                finished.Add(row);
                lastFolder = folder;
                FinishedTab.Content = $"Finished ({finished.Count})";
                if (inspectingFinished) Cards.Items.Add(row);
                if (preferences.RememberHistory && item.Bytes > 0)
                {
                    preferences.Record(new(DateTimeOffset.Now, item.Bytes, output.Bytes, output.Used.Options?.Hevc == true, output.File.Name));
                    Persist();
                }
            }, (i, error) =>
            {
                index = -1;
                Overall.Value = (i + 1) * 100d / jobs.Count;
                ReportOverall();
                if (error != null)
                {
                    var row = jobs[i];
                    row.Failure = error switch
                    {
                        ArgumentOutOfRangeException => "Check target or bitrate",
                        NotSupportedException => "Unsupported codec or profile",
                        _ => "Check the input, free space and folder access"
                    };
                    row.Ready(row.Expected, false);
                }
                RunningTotals();
            }, () => { elapsed.Stop(); Stage.Text = "Queue paused"; }, job.Token);
            Message(failures == 0 ? (jobs.Count == queue.Count ? "" : $"{queue.Count - jobs.Count} left in the queue.") : $"{failures} failed. Change settings or reimport to retry.");
            inspectingFinished = failures == 0;
        }
        catch (Exception) when (job.IsCancellationRequested)
        {
            Message("Cancelled. Completed videos are in Finished.");
            inspectingFinished = false;
        }
        catch (Exception) { Message("Unable to finish. Check the destination and available space."); }
        finally
        {
            elapsed.Stop();
            queue.RemoveAll(x => x.Result != null);
            batch = null;
            Finish();
        }
    }
}

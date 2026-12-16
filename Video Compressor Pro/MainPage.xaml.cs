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
        Rate.ValueChanged += (_, _) => UpdateEstimate();
    }

    private static string Bitrate(uint bits) => bits > 0 ? $"{bits / 1000d:N1} kbps" : "rate unavailable";
    private static string Codec(string? subtype) => string.IsNullOrWhiteSpace(subtype) ? "codec unavailable" : subtype;
    private static string Size(long bytes) => bytes > 0 ? $"{bytes:N0} bytes" : "size unavailable";

    private static string Summary(long bytes, Savings? savings) =>
        Size(bytes) + (savings is not { } delta ? " · savings unavailable" :
            $" · {Math.Abs(delta.Bytes):N0} bytes ({Math.Abs(delta.Percent):N1}%) {(delta.Bytes < 0 ? "larger" : "saved")}");

    private Plan? SelectedPlan() => source == null ? null : Method.SelectedIndex >= 4
        ? Plan.Preset((Mode)Method.SelectedIndex, source.Video.Width, source.Video.Height, source.Fps, source.Video.Bitrate)
        : Plan.Create((Mode)Method.SelectedIndex,
        Rate.Value, source.Bytes, source.Duration, source.HasAudio, Retry.IsChecked == true);

    private void UpdateEstimate()
    {
        Warnings.Text = Prediction.Text = "";
        if (source == null) return;
        var plan = SelectedPlan();
        var estimate = plan == null ? null : source.Predict(plan.Rate);
        Start.IsEnabled = Open.IsEnabled && plan != null;
        if (estimate == null || plan == null)
        {
            Prediction.Text = "Invalid value or too little space for audio, MP4 overhead and video.";
            return;
        }
        var expected = estimate.Bytes + plan.Reserve;
        Prediction.Text = (plan.Target > 0 ? $"Approximate target {Size(plan.Target)} · {plan.Rate:N0} kbps video\n" : $"{plan.Rate:N0} kbps video\n") +
            $"Original {Size(source.Bytes)} → Estimated output · " + Summary(expected, Savings.Compare(source.Bytes, expected)) +
            "\nBased on requested rates. Encoder variation and MP4 overhead can change the result.";
        var messages = new List<string>();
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
        Method.IsEnabled = Retry.IsEnabled = Open.IsEnabled = Start.IsEnabled = Rate.IsEnabled = Hardware.IsEnabled = false;
        Bar.Value = 0;
        Status.Text = "";
    }

    private void Finish()
    {
        active?.Dispose();
        active = null;
        Stop.IsEnabled = false;
        Method.IsEnabled = Retry.IsEnabled = Open.IsEnabled = Rate.IsEnabled = Hardware.IsEnabled = true;
        Start.IsEnabled = SelectedPlan() != null;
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
            var file = await picker.PickSingleFileAsync();
            if (file != null) await Import(file);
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
            if (items.Count == 1 && items[0] is StorageFile file) await Import(file);
            else Status.Text = "Drop a single video file.";
        }
        catch (Exception) { Status.Text = "Cannot read the dropped file."; }
        finally { deferral.Complete(); Finish(); }
    }

    private async Task Import(StorageFile file)
    {
        try
        {
            source = null;
            Preview.Source = null;
            Actual.Text = "";
            UpdateEstimate();
            Details.Text = "Reading video…";
            source = await Source.ReadAsync(file, default);
            await DisplayAsync(source);
        }
        catch (Exception)
        {
            source = null;
            UpdateEstimate();
            Actual.Text = "";
            Preview.Source = null;
            Details.Text = "Unable to open this video. Check file access, format and installed codecs.";
        }
    }

    private async void Encode(object sender, RoutedEventArgs args)
    {
        if (source == null || active != null || SelectedPlan() is not { } plan) return;
        try
        {
            var picker = new FolderPicker();
            picker.FileTypeFilter.Add("*");
            Prepare(picker);
            var folder = await picker.PickSingleFolderAsync();
            if (folder == null) return;
            Actual.Text = "";
            var job = active = new CancellationTokenSource();
            Stop.IsEnabled = true;
            Status.Text = "Preparing and compressing…";
            var progress = new Progress<double>(value =>
            {
                if (active == job && value < 0) Status.Text = "Over target. Retrying once from the original…";
                if (active == job && double.IsFinite(value)) Bar.Value = Math.Clamp(value, 0, 100);
            });
            var output = await Compression.RunAsync(source, folder, plan, Hardware.IsChecked == true, progress, job.Token);
            Bar.Value = 100;
            Actual.Text = $"Original {Size(source.Bytes)} → Measured output at {output.Used.Rate:N0} kbps requested · " +
                Summary(output.Bytes, Savings.Compare(source.Bytes, output.Bytes));
            if (plan.Target > 0)
                Actual.Text += $"\nTarget deviation {plan.Deviation(output.Bytes):+0.00;-0.00;0}%";
            Status.Text = $"Saved to {output.File.Path}";
        }
        catch (OperationCanceledException) { Status.Text = "Cancelled."; }
        catch (ArgumentOutOfRangeException) { Status.Text = "Enter a whole bitrate from 1 to 100,000 kbps."; }
        catch (NotSupportedException) { Status.Text = "Unsupported video or encoding settings. Check codecs and bitrate."; }
        catch (Exception) { Status.Text = "Compression failed. Check the video, folder permissions and free space."; }
        finally { Finish(); }
    }

    private void Cancel(object? sender = null, RoutedEventArgs? args = null)
    {
        Stop.IsEnabled = false;
        Status.Text = "Cancelling…";
        active?.Cancel();
    }
}

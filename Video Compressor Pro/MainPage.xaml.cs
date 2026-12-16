using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Storage.FileProperties;
using Video_Compressor_Pro.Services;
using Windows.Storage.Pickers;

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
        Rate.ValueChanged += (_, _) => UpdateEstimate();
    }

    private static string Bitrate(uint bits) => bits > 0 ? $"{bits / 1000d:N1} kbps" : "rate unavailable";
    private static string Codec(string? subtype) => string.IsNullOrWhiteSpace(subtype) ? "codec unavailable" : subtype;
    private static string Size(long bytes) => bytes > 0 ? $"{bytes:N0} bytes" : "size unavailable";

    private static string Summary(long bytes, Savings? savings) =>
        Size(bytes) + (savings is not { } delta ? " · savings unavailable" :
            $" · {Math.Abs(delta.Bytes):N0} bytes ({Math.Abs(delta.Percent):N1}%) {(delta.Bytes < 0 ? "larger" : "saved")}");

    private void UpdateEstimate()
    {
        Warnings.Text = Prediction.Text = "";
        if (source == null) return;
        var estimate = source.Predict(Rate.Value);
        if (estimate == null)
        {
            Prediction.Text = "Estimate unavailable. Check the bitrate.";
            return;
        }
        Prediction.Text = "Estimated output · " + Summary(estimate.Bytes, estimate.Savings) +
            "\nBased on requested rates. Encoder variation and MP4 overhead can change the result.";
        var messages = new List<string>();
        if (estimate.MayGrow) messages.Add("The output may be as large as the source or larger.");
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
        Open.IsEnabled = Start.IsEnabled = Rate.IsEnabled = Hardware.IsEnabled = false;
        Bar.Value = 0;
        Status.Text = "";
    }

    private void Finish()
    {
        active?.Dispose();
        active = null;
        Stop.IsEnabled = false;
        Open.IsEnabled = Rate.IsEnabled = Hardware.IsEnabled = true;
        Start.IsEnabled = source != null;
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
            if (file == null) return;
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
        finally { Finish(); }
    }

    private async void Encode(object sender, RoutedEventArgs args)
    {
        if (source == null || active != null) return;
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
                if (active == job && double.IsFinite(value)) Bar.Value = Math.Clamp(value, 0, 100);
            });
            var output = await Compression.RunAsync(source, folder, Rate.Value, Hardware.IsChecked == true, progress, job.Token);
            Bar.Value = 100;
            Actual.Text = $"Measured output at {Rate.Value:N0} kbps requested · " +
                Summary(output.Bytes, Savings.Compare(source.Bytes, output.Bytes));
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

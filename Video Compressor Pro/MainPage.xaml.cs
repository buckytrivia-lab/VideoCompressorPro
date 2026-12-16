using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Video_Compressor_Pro.Services;
using Windows.Storage.Pickers;

namespace Video_Compressor_Pro;

public sealed partial class MainPage : Page
{
    private Source? source;
    private CancellationTokenSource? active;
    private bool closing;
    private MainWindow window = null!;

    public MainPage() => InitializeComponent();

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
            Details.Text = "Reading video…";
            source = await Source.ReadAsync(file, default);
            Details.Text = $"{file.Name} · {source.Video.Width} × {source.Video.Height} · {source.Duration:g}";
        }
        catch (Exception)
        {
            source = null;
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
            var job = active = new CancellationTokenSource();
            Stop.IsEnabled = true;
            Status.Text = "Preparing and compressing…";
            var progress = new Progress<double>(value =>
            {
                if (active == job && double.IsFinite(value)) Bar.Value = Math.Clamp(value, 0, 100);
            });
            var output = await Compression.RunAsync(source, folder, Rate.Value, Hardware.IsChecked == true, progress, job.Token);
            Bar.Value = 100;
            Status.Text = $"Saved to {output.Path}";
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

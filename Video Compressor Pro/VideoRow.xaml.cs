using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;
using Video_Compressor_Pro.Services;
using Windows.Storage.FileProperties;

namespace Video_Compressor_Pro;

public sealed partial class VideoRow : UserControl
{
    internal Source Item { get; }
    internal Output? Result { get; private set; }
    internal long? Expected { get; private set; }
    internal string? Failure { get; set; }
    internal const int ColumnThreshold = 940;
    private int generation;

    internal bool CanRemove { set => RemoveButton.IsEnabled = value; }

    internal VideoRow(Source item, Action<VideoRow> remove)
    {
        InitializeComponent();
        Item = item;
        FileName.Text = item.File.Name;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(RemoveButton, $"Remove {FileName.Text} from list");
        RemoveButton.Click += (_, _) => remove(this);
        var video = item.Video;
        var audio = item.Audio;
        var extension = Path.GetExtension(item.File.Name).TrimStart('.');
        FileTypeText.Text = extension.Length > 0 ? extension.ToUpperInvariant() : "—";
        InputSize.Text = MainPage.Size(item.Bytes);
        var duration = item.Duration;
        LengthText.Text = $"{(int)duration.TotalHours:00}:{duration.Minutes:00}:{duration.Seconds:00}";
        DimensionsText.Text = $"{video.Width} × {video.Height}";
        CompactMetadata.Text = $"{FileTypeText.Text} · {InputSize.Text} · {LengthText.Text} · {DimensionsText.Text}";
        ToolTipService.SetToolTip(Info, $"{FileName.Text}\n{item.Orientation} · {video.Subtype} · {item.Fps:0.###} fps · {Rate(video.Bitrate)}\n" +
            (audio == null ? "No audio detected" : $"{audio.Subtype} · {Rate(audio.Bitrate)}"));
        Loaded += LoadPreview;
        Unloaded += (_, _) => { generation++; Still.Source = null; Glyph.Visibility = Visibility.Visible; };
    }

    private static string Rate(uint bits) => bits == 0 ? "rate unavailable" : $"{bits / 1000d:N0} kbps";

    private async void LoadPreview(object sender, RoutedEventArgs args)
    {
        int request = ++generation;
        try
        {
            using var image = await Item.ThumbnailAsync();
            if (request != generation || image?.Type != ThumbnailType.Image) return;
            var bitmap = new BitmapImage { DecodePixelWidth = 192 };
            await bitmap.SetSourceAsync(image);
            if (request != generation) return;
            Still.Source = bitmap;
            Glyph.Visibility = Visibility.Collapsed;
        }
        catch (Exception) { /* The play glyph remains for unavailable previews. */ }
    }

    private void ResizeCard(object sender, SizeChangedEventArgs args)
    {
        bool small = args.NewSize.Width < 530;
        bool wide = args.NewSize.Width >= ColumnThreshold;
        Metadata.Visibility = wide ? Visibility.Visible : Visibility.Collapsed;
        CompactMetadata.Visibility = wide ? Visibility.Collapsed : Visibility.Visible;
        OutputWidth.Width = wide ? new GridLength(166) : GridLength.Auto;
        StatusWidth.Width = wide ? new GridLength(110) : GridLength.Auto;
        Grid.SetColumnSpan(Info, small ? 4 : 1);
        Grid.SetRow(Figures, small ? 1 : 0);
        Grid.SetColumn(Figures, small ? 0 : 3);
        Grid.SetColumnSpan(Figures, small ? 4 : 1);
        Grid.SetRow(TagArea, small ? 1 : 0);
        Grid.SetColumnSpan(TagArea, small ? 2 : 1);
        Figures.Margin = small ? new Thickness(0,6,0,0) : default;
        Thumb.Width = small ? 64 : 96;
        Thumb.Height = small ? 40 : 56;
    }

    private void Label(string text, bool positive)
    {
        Positive.Visibility = positive ? Visibility.Visible : Visibility.Collapsed;
        Neutral.Visibility = positive ? Visibility.Collapsed : Visibility.Visible;
        Badge.Text = StateLabel.Text = text;
    }

    internal void Ready(long? bytes, bool waiting)
    {
        Expected = bytes;
        Meta.Text = Item.Fps > 0 ? $"{Item.Fps:0.###} fps" : "Frame rate unavailable";
        Original.Text = $"Original {MainPage.Size(Item.Bytes)}";
        EstimateText.Text = bytes.HasValue ? $"Estimated {MainPage.Size(bytes.Value)}" : "Check settings";
        Progress.Value = 0;
        Progress.Visibility = waiting ? Visibility.Visible : Visibility.Collapsed;
        Highlight.Visibility = Visibility.Collapsed;
        var delta = bytes.HasValue ? Savings.Compare(Item.Bytes, bytes.Value) : null;
        if (Failure != null) { Meta.Text = Failure; Label("Failed", false); }
        else if (waiting) Label("Waiting", false);
        else if (delta is { } d) Label(d.Bytes > 0 ? $"Saving {d.Percent:0.#}%" : d.Bytes == 0 ? "Same size" : $"{-d.Percent:0.#}% larger", d.Bytes > 0);
        else Label("Unavailable", false);
    }

    internal void Report(int percent)
    {
        Highlight.Visibility = Progress.Visibility = Visibility.Visible;
        Progress.Value = percent;
        EstimateText.Text = $"{percent}%";
        Label("Active", false);
    }

    internal void Complete(Output result, string codec, string deviation)
    {
        Result = result;
        Progress.Visibility = Highlight.Visibility = EstimateText.Visibility = Visibility.Collapsed;
        Measured.Visibility = result.Bytes <= Item.Bytes ? Visibility.Visible : Visibility.Collapsed;
        Growth.Visibility = result.Bytes > Item.Bytes ? Visibility.Visible : Visibility.Collapsed;
        Original.Text = $"Was {MainPage.Size(Item.Bytes)}";
        Growth.Text = Measured.Text = $"Now {MainPage.Size(result.Bytes)}";
        Meta.Text += $" · {codec}{deviation}";
        ToolTipService.SetToolTip(Figures, $"{result.File.Path}\n{result.Bytes:N0} bytes · {result.Used.Rate:N0} kbps requested{deviation}");
        Label(result.Bytes > Item.Bytes ? "Larger" : "Done", result.Bytes <= Item.Bytes);
    }
}

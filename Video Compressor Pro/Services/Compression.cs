using Windows.Media.MediaProperties;
using Windows.Media.Transcoding;
using Windows.Storage;
using Windows.Storage.FileProperties;

namespace Video_Compressor_Pro.Services;

internal sealed record Source(StorageFile File, TimeSpan Duration, VideoEncodingProperties Video,
    AudioEncodingProperties? Audio, long Bytes, VideoOrientation Orientation)
{
    public bool HasAudio => Audio != null;
    public double Fps => Video.FrameRate is { Denominator: > 0 } rate ? (double)rate.Numerator / rate.Denominator : 0;

    public Estimate? Predict(double kbps) => Estimate.Calculate(Duration, Bytes, kbps, HasAudio,
        Video.Bitrate, Video.Width, Video.Height, Fps);

    public async Task<StorageItemThumbnail?> ThumbnailAsync() =>
        await File.GetThumbnailAsync(ThumbnailMode.VideosView, 240, ThumbnailOptions.ResizeThumbnail);

    public static async Task<Source> ReadAsync(StorageFile file, CancellationToken token)
    {
        var profile = await MediaEncodingProfile.CreateFromFileAsync(file).AsTask(token);
        var properties = await file.Properties.GetVideoPropertiesAsync().AsTask(token);
        if (profile.Video is not { Width: > 0, Height: > 0 } video || properties.Duration <= TimeSpan.Zero)
            throw new InvalidDataException("No readable video stream.");
        var size = (await file.GetBasicPropertiesAsync().AsTask(token)).Size;
        return new(file, properties.Duration, video, profile.Audio, checked((long)size), properties.Orientation);
    }
}

internal sealed record Output(StorageFile File, long Bytes, Plan Used);

internal static class Compression
{
    public const uint AudioBits = 128000;
    public static bool ValidRate(double kbps) =>
        double.IsFinite(kbps) && kbps is >= 1 and <= 100000 && kbps == Math.Truncate(kbps);

    public static MediaEncodingProfile Profile(VideoEncodingProperties input, bool audio, double kbps, EncodingOptions? settings = null)
    {
        if (!ValidRate(kbps))
            throw new ArgumentOutOfRangeException(nameof(kbps));
        var options = settings ?? new EncodingOptions();
        var profile = options.Hevc ? MediaEncodingProfile.CreateHevc(VideoEncodingQuality.HD720p)
            : MediaEncodingProfile.CreateMp4(VideoEncodingQuality.HD720p);
        var video = profile.Video;
        (video.Width, video.Height) = options.Fit(input.Width, input.Height);
        video.Bitrate = (uint)kbps * 1000;
        if (input.FrameRate is not { Numerator: > 0, Denominator: > 0 } rate)
            throw new NotSupportedException("Frame rate unavailable.");
        var limit = options.Fps > 0 && (double)rate.Numerator / rate.Denominator > options.Fps;
        video.FrameRate.Numerator = limit ? options.Fps : rate.Numerator;
        video.FrameRate.Denominator = limit ? 1u : rate.Denominator;
        if (input.PixelAspectRatio is { Numerator: > 0, Denominator: > 0 } aspect)
        {
            video.PixelAspectRatio.Numerator = aspect.Numerator;
            video.PixelAspectRatio.Denominator = aspect.Denominator;
        }
        profile.Video = video;
        profile.Audio = audio && options.Audio > 0 ? AudioEncodingProperties.CreateAac(48000, 2, options.Audio) : null;
        return profile;
    }

    public static bool Retry(bool hardware, TranscodeFailureReason reason) =>
        hardware && reason is TranscodeFailureReason.InvalidProfile or TranscodeFailureReason.CodecNotFound or TranscodeFailureReason.Unknown;

    public static async Task<Output> RunAsync(Source source, StorageFolder folder, Plan plan,
        bool hardware, IProgress<double> progress, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        // Avoid applying cached duration, dimensions and estimates to replaced inputs.
        if ((await source.File.GetBasicPropertiesAsync().AsTask(token)).Size != (ulong)source.Bytes)
            throw new InvalidDataException("The source size changed. Import it again.");
        StorageFile? retained = null;
        long firstBytes = 0;
        var initial = plan;
        try
        {
            while (true)
            {
                token.ThrowIfCancellationRequested();
                MediaEncodingProfile profile;
                try { profile = Profile(source.Video, source.HasAudio, plan.Rate, plan.Options); }
                catch (Exception) when (plan.Options?.Hevc == true)
                {
                    plan = plan with { Options = plan.Options with { Hevc = false } };
                    continue;
                }
                var partial = await folder.CreateFileAsync($".vcp-{Guid.NewGuid():N}.mp4", CreationCollisionOption.FailIfExists);
                bool keep = false;
                try
                {
                    token.ThrowIfCancellationRequested();
                    var encoder = new MediaTranscoder { AlwaysReencode = true, HardwareAccelerationEnabled = hardware };
                    var prepared = await encoder.PrepareFileTranscodeAsync(source.File, partial, profile).AsTask(token);
                    if (!prepared.CanTranscode)
                    {
                        if (plan.Options?.Hevc == true)
                        {
                            plan = plan with { Options = plan.Options with { Hevc = false } };
                            continue;
                        }
                        if (Retry(hardware, prepared.FailureReason))
                        {
                            hardware = false;
                            continue;
                        }
                        throw new NotSupportedException("Windows rejected this input or encoding profile.");
                    }
                    await prepared.TranscodeAsync().AsTask(token, progress);
                    token.ThrowIfCancellationRequested();
                    var result = await MediaEncodingProfile.CreateFromFileAsync(partial).AsTask(token);
                    var duration = (await partial.Properties.GetVideoPropertiesAsync().AsTask(token)).Duration;
                    var bytes = checked((long)(await partial.GetBasicPropertiesAsync().AsTask(token)).Size);
                    if (bytes <= 0 || result.Container?.Subtype != profile.Container.Subtype ||
                        result.Video?.Subtype != profile.Video.Subtype || result.Audio?.Subtype != profile.Audio?.Subtype ||
                        result.Video.Width != profile.Video.Width || result.Video.Height != profile.Video.Height ||
                        duration <= TimeSpan.Zero || Math.Abs((duration - source.Duration).TotalSeconds) > 0.5)
                    {
                        if (plan.Options?.Hevc == true)
                        {
                            plan = plan with { Options = plan.Options with { Hevc = false } };
                            continue;
                        }
                        throw new InvalidDataException("Output validation failed.");
                    }

                    if (plan.Adjust(bytes) is { } next)
                    {
                        initial = plan;
                        retained = partial;
                        keep = true;
                        firstBytes = bytes;
                        plan = next;
                        progress.Report(-1);
                        continue;
                    }

                    // Rename is the commit point. Cancellation cannot interrupt publication.
                    token.ThrowIfCancellationRequested();
                    var chooseFirst = retained != null && Math.Abs(firstBytes - plan.Target) < Math.Abs(bytes - plan.Target)
                        && bytes > plan.Target;
                    var winner = chooseFirst ? retained! : partial;
                    await winner.RenameAsync(Path.GetFileNameWithoutExtension(source.File.Name) + " compressed.mp4",
                        NameCollisionOption.GenerateUniqueName);
                    if (chooseFirst)
                    {
                        retained = null;
                        return new(winner, firstBytes, initial);
                    }
                    keep = true;
                    return new(winner, bytes, plan);
                }
                finally
                {
                    if (!keep) await partial.DeleteAsync(StorageDeleteOption.PermanentDelete);
                }
            }
        }
        finally
        {
            if (retained != null) await retained.DeleteAsync(StorageDeleteOption.PermanentDelete);
        }
    }
}

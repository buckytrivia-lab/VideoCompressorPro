using System.Security.Cryptography;
using System.Diagnostics;
using Windows.Graphics.Imaging;
using Video_Compressor_Pro.Services;
using Windows.Media.Editing;
using Windows.Media.MediaProperties;
using Windows.Media.Transcoding;
using Windows.Storage;

internal static class NativeTests
{
    public static void Configuration()
    {
        var input = VideoEncodingProperties.CreateH264();
        input.Width = 1920;
        input.Height = 1080;
        input.FrameRate.Numerator = 30000;
        input.FrameRate.Denominator = 1001;
        var p = Compression.Profile(input, true, 1800);
        Check(p.Video is { Width: 1920, Height: 1080, Bitrate: 1800000 } &&
            p.Video.FrameRate.Numerator == 30000 && p.Video.FrameRate.Denominator == 1001 &&
            p.Audio.Bitrate == 128000 && Compression.Profile(input, false, 500).Audio == null);
        foreach (var bad in new[] { double.NaN, double.PositiveInfinity, -1, 0, 1.5, 100001 })
        {
            try { Compression.Profile(input, true, bad); }
            catch (ArgumentOutOfRangeException) { continue; }
            throw new Exception("Accepted invalid bitrate");
        }
    }

    public static void Fallback() => Check(Compression.Retry(true, TranscodeFailureReason.InvalidProfile) &&
        !Compression.Retry(false, TranscodeFailureReason.InvalidProfile) &&
        Compression.Retry(true, TranscodeFailureReason.Unknown) && !Compression.Retry(false, TranscodeFailureReason.Unknown));

    public static async Task Exercise(bool audio)
    {
        var dir = Directory.CreateTempSubdirectory("vcp-test-");
        try
        {
            var folder = await StorageFolder.GetFolderFromPathAsync(dir.FullName);
            var file = await folder.CreateFileAsync("sample.mp4");
            var movie = new MediaComposition();
            for (int i = 0; i < 60; i++)
                movie.Clips.Add(MediaClip.CreateFromColor(Windows.UI.Color.FromArgb(255, (byte)(i * 31), 80, 160),
                    TimeSpan.FromMilliseconds(100)));
            var profile = MediaEncodingProfile.CreateMp4(VideoEncodingQuality.HD720p);
            if (audio)
            {
                var wave = await folder.CreateFileAsync("tone.wav");
                using (var writer = new BinaryWriter(File.OpenWrite(wave.Path)))
                {
                    const int size = 48000 * 6 * 2;
                    writer.Write("RIFF"u8); writer.Write(36 + size); writer.Write("WAVEfmt "u8);
                    writer.Write(16); writer.Write((short)1); writer.Write((short)1);
                    writer.Write(48000); writer.Write(96000); writer.Write((short)2); writer.Write((short)16);
                    writer.Write("data"u8); writer.Write(size);
                    for (int i = 0; i < size / 2; i++)
                        writer.Write((short)(4000 * Math.Sin(2 * Math.PI * 440 * i / 48000)));
                }
                movie.BackgroundAudioTracks.Add(await BackgroundAudioTrack.CreateFromFileAsync(wave));
            }
            else profile.Audio = null;
            Check(await movie.RenderToFileAsync(file, MediaTrimmingPreference.Precise, profile) == TranscodeFailureReason.None);
            var hash = SHA256.HashData(File.ReadAllBytes(file.Path));
            var source = await Source.ReadAsync(file, default);
            Check(source.HasAudio == audio);
            var existing = await folder.CreateFileAsync("sample compressed.mp4");
            await File.WriteAllTextAsync(existing.Path, "keep");
            var reports = new Reports();
            var measured = await Compression.RunAsync(source, folder, new Plan(450), audio, reports, default);
            var output = measured.File;
            Check(output.Name == Path.GetFileName(output.Path) && output.Name.StartsWith("sample compressed") && output.Name != existing.Name);
            Check(measured.Bytes == new FileInfo(output.Path).Length && source.Bytes == new FileInfo(file.Path).Length);
            Check(source.Fps > 0 && source.Video.Subtype == "H264" && source.Predict(450) != null);
            using (var thumbnail = await source.ThumbnailAsync())
                Console.WriteLine($"Thumbnail: {thumbnail?.Type}, bytes={thumbnail?.Size}, estimate={source.Predict(450)?.Bytes}");
            Check(reports.Count > 0 && await File.ReadAllTextAsync(existing.Path) == "keep");
            var decoded = new MediaComposition();
            decoded.Clips.Add(await MediaClip.CreateFromFileAsync(output));
            using var frame = await decoded.GetThumbnailAsync(TimeSpan.FromSeconds(3), 160, 90, VideoFramePrecision.NearestFrame);
            Check(frame.Size > 0);
            Console.WriteLine($"audio={audio}, input={new FileInfo(file.Path).Length}, output={new FileInfo(output.Path).Length}, duration={decoded.Duration}, reports={reports.Count}");
            var target = Plan.Create(Mode.MB, 0.3, source.Bytes, source.Duration, audio, true)!;
            using var process = Process.GetCurrentProcess();
            long Memory()
            {
                process.Refresh();
                return process.PrivateMemorySize64 / 1048576;
            }
            var baseline = Memory();
            var timer = Stopwatch.StartNew();
            var sized = await Compression.RunAsync(source, folder, target, audio, reports, default);
            timer.Stop();
            Console.WriteLine($"preferred={audio} elapsed={timer.ElapsedMilliseconds}ms privateMiB={baseline}->{Memory()}");
            Check(sized.Bytes > 0 && sized.Used.Rate <= target.Rate);
            Console.WriteLine($"target={target.Target} rates={target.Rate}/{sized.Used.Rate} measured={sized.Bytes} deviation={target.Deviation(sized.Bytes):F2}%");
            if (audio)
            {
                timer.Restart();
                var software = await Compression.RunAsync(source, folder, target, false, reports, default);
                timer.Stop();
                Console.WriteLine($"software elapsed={timer.ElapsedMilliseconds}ms privateMiB={Memory()}");
                var original = await Samples(file);
                Console.WriteLine($"Sample RGB MAE preferred={Error(original, await Samples(sized.File)):F2} software={Error(original, await Samples(software.File)):F2}");
                Console.WriteLine($"Software request {software.Used.Rate} kbps, {software.Bytes} bytes, deviation {target.Deviation(software.Bytes):F2}%");
                Check(software.Bytes > 0);
                // Use the larger generated MP4 to exercise an actual reduction on the same content.
                var larger = await Source.ReadAsync(software.Bytes > sized.Bytes ? software.File : sized.File, default);
                var reduction = Plan.Create(Mode.Reduction, 40, larger.Bytes, larger.Duration, larger.HasAudio, true);
                if (reduction != null)
                {
                    foreach (var prefer in new[] { true, false })
                    {
                        var tracking = new Reports();
                        timer.Restart();
                        var reduced = await Compression.RunAsync(larger, folder, reduction, prefer, tracking, default);
                        timer.Stop();
                        Check(tracking.Retries <= 1 && reduced.Bytes == new FileInfo(reduced.File.Path).Length);
                        Console.WriteLine($"Reduction preferred={prefer} input={larger.Bytes} target={reduction.Target} result={reduced.Bytes} deviation={reduction.Deviation(reduced.Bytes):F2}% retries={tracking.Retries} elapsed={timer.ElapsedMilliseconds}ms privateMiB={Memory()}");
                        await reduced.File.DeleteAsync(StorageDeleteOption.PermanentDelete);
                    }
                }
                else Console.WriteLine("40% reduction infeasible for generated stream");
            }
            if (audio)
            {
                if (await EncodingOptions.SupportsHevc())
                {
                    var preferred = new Plan(450, Options: new EncodingOptions(Hevc: true));
                    var hevc = await Compression.RunAsync(source, folder, preferred, true, reports, default);
                    var read = await Source.ReadAsync(hevc.File, default);
                    Console.WriteLine($"HEVC preference produced {read.Video.Subtype}");
                    Check(read.Video.Subtype == (hevc.Used.Options!.Hevc ? "HEVC" : "H264"));
                    await hevc.File.DeleteAsync(StorageDeleteOption.PermanentDelete);
                }
                var advanced = new Plan(350, Options: new EncodingOptions(480, 24, 0));
                var scaled = await Compression.RunAsync(source, folder, advanced, false, reports, default);
                var info = await Source.ReadAsync(scaled.File, default);
                Console.WriteLine($"Scaled {info.Video.Width}x{info.Video.Height} {info.Fps} fps, audio={info.HasAudio}");
                Check(info.Video.Height == 480 && !info.HasAudio && info.Fps is > 0 and <= 24.1);
            }
            try
            {
                await Compression.RunAsync(source with { Bytes = source.Bytes + 1 }, folder, new Plan(500), false, reports, default);
                throw new Exception("Stale metadata accepted");
            }
            catch (InvalidDataException) { }
            for (int attempt = 0; attempt < 2; attempt++)
            {
                using var stop = new CancellationTokenSource();
                timer.Restart();
                try
                {
                    await Compression.RunAsync(source, folder, new Plan(500), false, new Reports(stop), stop.Token);
                    throw new Exception("Cancellation ignored");
                }
                catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
                Console.WriteLine($"Cancel run {attempt + 1} including prepare and cleanup {timer.ElapsedMilliseconds}ms privateMiB={Memory()}");
            }
            var recovered = await Compression.RunAsync(source, folder, new Plan(450), audio, reports, default);
            Check(recovered.Bytes > 0);
            await recovered.File.DeleteAsync(StorageDeleteOption.PermanentDelete);
            Console.WriteLine($"Recovery privateMiB={Memory()}");
            Check(dir.GetFiles("*.mp4").Length == (audio ? 6 : 4) && hash.SequenceEqual(SHA256.HashData(File.ReadAllBytes(file.Path))));
            var corrupt = await folder.CreateFileAsync("bad.mp4");
            await File.WriteAllTextAsync(corrupt.Path, "invalid");
            try { await Source.ReadAsync(corrupt, default); }
            catch (Exception e) when (e is not OperationCanceledException) { return; }
            throw new Exception("Corrupt input accepted");
        }
        finally { dir.Delete(true); }
    }

    // Small, time-aligned decoded previews. This only measures sampled RGB differences.
    private static async Task<byte[]> Samples(StorageFile file)
    {
        var composition = new MediaComposition();
        composition.Clips.Add(await MediaClip.CreateFromFileAsync(file));
        var samples = new List<byte>();
        foreach (int ms in new[] { 550, 2550, 4550 })
        {
            using var stream = await composition.GetThumbnailAsync(TimeSpan.FromMilliseconds(ms), 160, 90,
                VideoFramePrecision.NearestFrame);
            var decoder = await BitmapDecoder.CreateAsync(stream);
            var pixels = (await decoder.GetPixelDataAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore,
                new BitmapTransform(), ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage)).DetachPixelData();
            for (int i = 0; i < pixels.Length; i++)
                if (i % 4 != 3) samples.Add(pixels[i]);
        }
        return samples.ToArray();
    }

    private static double Error(byte[] input, byte[] output)
    {
        Check(input.Length == output.Length && input.Length > 0);
        return input.Zip(output, (a, b) => Math.Abs(a - b)).Average();
    }

    private sealed class Reports(CancellationTokenSource? stop = null) : IProgress<double>
    {
        public int Count;
        public int Retries;
        public void Report(double value)
        {
            if (value < 0) Interlocked.Increment(ref Retries);
            Interlocked.Increment(ref Count);
            stop?.Cancel();
        }
    }

    private static void Check(bool ok, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
    {
        if (!ok) throw new Exception($"Native check at line {line}");
    }
}

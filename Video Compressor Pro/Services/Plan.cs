namespace Video_Compressor_Pro.Services;

internal enum Mode { Bitrate, MB, GB, Reduction, Small, Balanced, Quality }

internal sealed record Plan(double Rate, long Target = 0, long Reserve = 0, bool Retry = false, EncodingOptions? Options = null)
{
    public static Plan? Preset(Mode mode, uint width, uint height, double fps, uint sourceBits)
    {
        if (width == 0 || height == 0 || !double.IsFinite(fps) || fps <= 0) return null;
        var density = mode switch { Mode.Small => 0.04, Mode.Balanced => 0.075, Mode.Quality => 0.13, _ => 0 };
        if (density == 0) return null;
        var rate = width * (double)height * fps * density / 1000;
        if (sourceBits > 0)
            rate = Math.Min(rate, sourceBits / 1000d * (mode == Mode.Small ? 0.5 : mode == Mode.Balanced ? 0.75 : 0.95));
        return new(Math.Clamp(Math.Round(rate), 64, 100000));
    }

    public static Plan? Create(Mode mode, double value, long original, TimeSpan duration, bool audio, bool retry, uint audioBits = Compression.AudioBits)
    {
        if (!double.IsFinite(value) || value <= 0 || duration <= TimeSpan.Zero) return null;
        if (mode == Mode.Bitrate) return Compression.ValidRate(value) ? new(value) : null;
        if (value > 9_000_000_000 || mode == Mode.Reduction && (value >= 100 || original <= 0)) return null;
        decimal bytes = mode switch
        {
            Mode.MB => (decimal)value * 1_000_000,
            Mode.GB => (decimal)value * 1_000_000_000,
            Mode.Reduction => original * (100m - (decimal)value) / 100m,
            _ => 0
        };
        var target = (long)bytes;
        var reserve = (long)decimal.Ceiling(4096m + target * 0.015m + duration.Ticks * 600m / TimeSpan.TicksPerSecond);
        if (target <= reserve) return null;
        var budget = (target - reserve) * 8m * TimeSpan.TicksPerSecond / duration.Ticks;
        var rate = decimal.Floor((budget - (audio ? audioBits : 0)) / 1000m);
        return rate < 64 ? null : new((double)Math.Min(rate, 100000), target, reserve, retry);
    }

    public decimal Deviation(long actual) => Target > 0 ? (actual - Target) * 100m / Target : 0;

    public Plan? Adjust(long actual)
    {
        if (!Retry || Target <= 0 || Deviation(actual) <= 2) return null;
        var reduced = Math.Floor(Rate * Target / actual * 0.97);
        return reduced >= 64 ? this with { Rate = reduced, Retry = false } : null;
    }
}

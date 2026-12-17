namespace Video_Compressor_Pro.Services;

internal readonly record struct Savings(long Bytes, decimal Percent)
{
    public static bool NoReduction(long original, long? estimated) =>
        original > 0 && estimated >= original;

    public static Savings? Compare(long original, long output) =>
        original > 0 && output >= 0 ? new(original - output, (original - output) * 100m / original) : null;
}

internal sealed record Estimate(long Bytes, Savings? Savings, bool Excessive, bool LowSourceRate)
{
    public bool MayGrow => Savings?.Bytes <= 0;

    public static Estimate? Calculate(TimeSpan? duration, long original, double videoKbps, bool hasAudio,
        uint sourceBits = 0, uint width = 0, uint height = 0, double fps = 0, uint audioBits = Compression.AudioBits)
    {
        if (!duration.HasValue || duration.Value <= TimeSpan.Zero || !Compression.ValidRate(videoKbps))
            return null;
        // Nominal stream payload only. Keep decimal precision through the final byte.
        var bits = (decimal)videoKbps * 1000 + (hasAudio ? audioBits : 0);
        var bytes = decimal.Ceiling(duration.Value.Ticks * bits / (8m * TimeSpan.TicksPerSecond));
        if (bytes > long.MaxValue) return null;

        var pixels = (double)width * height * fps;
        var known = width > 0 && height > 0 && fps is >= 1 and <= 240;
        var low = known && sourceBits > 0 && sourceBits / pixels < 0.025;
        var aggressive = known && videoKbps * 1000 / pixels < 0.035 ||
                         sourceBits > 0 && videoKbps * 1000 < sourceBits * 0.2;
        return new((long)bytes, Services.Savings.Compare(original, (long)bytes), aggressive, low);
    }
}

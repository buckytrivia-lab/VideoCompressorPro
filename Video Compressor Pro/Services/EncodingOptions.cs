using Windows.Media.Core;

namespace Video_Compressor_Pro.Services;

internal sealed record EncodingOptions(uint ShortEdge = 0, uint Fps = 0, uint Audio = 128000, bool Hevc = false)
{
    public (uint Width, uint Height) Fit(uint width, uint height)
    {
        if (ShortEdge is not (0 or 480 or 720 or 1080 or 2160) || Fps is not (0 or 24 or 30 or 60) ||
            Audio is not (0 or 96000 or 128000 or 192000) || width == 0 || height == 0)
            throw new ArgumentOutOfRangeException();
        var edge = Math.Min(width, height);
        if (ShortEdge == 0 || ShortEdge >= edge) return (width, height);
        uint Scale(uint size) => checked((uint)Math.Round(size * (double)ShortEdge / edge / 2) * 2);
        return (Scale(width), Scale(height));
    }

    public double Limit(double fps) => Fps == 0 ? fps : Math.Min(Fps, fps);

    public static async Task<bool> SupportsHevc()
    {
        try
        {
            var query = new CodecQuery();
            return (await query.FindAllAsync(CodecKind.Video, CodecCategory.Encoder, "HEVC")).Count > 0 &&
                   (await query.FindAllAsync(CodecKind.Video, CodecCategory.Decoder, "HEVC")).Count > 0;
        }
        catch (Exception) { return false; }
    }
}

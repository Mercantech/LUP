using Mercantec.Tech.Api.Students;
using SkiaSharp;

namespace Mercantec.Tech.Api.Storage;

internal static class ProjectMediaValidation
{
    // A generic preview (including one produced by an older worker) is never an approval.
    internal static string VerifiedVideoKey(Guid fileId) => $"previews/{fileId:N}/verified-video.mp4";

    internal static async Task<Stream?> PrepareAsync(Stream source, string type, CancellationToken ct)
    {
        if (type is "video/mp4" or "video/webm")
        {
            // Sniff the container here. Only the isolated converter can declare a stream playable.
            var header = new byte[16];
            if (await source.ReadAtLeastAsync(header, header.Length, false, ct) < header.Length) return null;
            source.Position = 0;
            if (type == "video/mp4" && !header.AsSpan(4, 4).SequenceEqual("ftyp"u8)) return null;
            if (type == "video/webm" && !header.AsSpan(0, 4).SequenceEqual(new byte[] { 0x1a, 0x45, 0xdf, 0xa3 })) return null;
            return source;
        }
        if (type is not ("image/jpeg" or "image/png" or "image/webp") || source.Length > 12 * 1024 * 1024) return null;
        var bytes = new byte[source.Length];
        await source.ReadExactlyAsync(bytes, ct);
        using var data = SKData.CreateCopy(bytes);
        using var codec = SKCodec.Create(data);
        if (codec == null || codec.EncodedFormat != (type switch
            {
                "image/jpeg" => SKEncodedImageFormat.Jpeg,
                "image/png" => SKEncodedImageFormat.Png,
                _ => SKEncodedImageFormat.Webp
            })) return null;
        var info = codec.Info;
        if (info.Width is <= 0 or > 10000 || info.Height is <= 0 or > 10000 || (long)info.Width * info.Height > 20_000_000) return null;
        var pixels = new SKImageInfo(info.Width, info.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var decoded = new SKBitmap(pixels);
        if (codec.GetPixels(pixels, decoded.GetPixels()) != SKCodecResult.Success) return null;
        var swapped = codec.EncodedOrigin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop
            or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;
        var width = swapped ? info.Height : info.Width;
        var height = swapped ? info.Width : info.Height;
        var scale = Math.Min(1d, 1920d / Math.Max(width, height));
        using var clean = new SKBitmap(Math.Max(1, (int)Math.Round(width * scale)), Math.Max(1, (int)Math.Round(height * scale)));
        using (var canvas = new SKCanvas(clean))
        {
            canvas.Clear(SKColors.Transparent);
            canvas.Scale((float)scale, (float)scale);
            ProfilePhotoImages.Orient(canvas, codec.EncodedOrigin, info.Width, info.Height);
            using var raster = SKImage.FromBitmap(decoded);
            canvas.DrawImage(raster, 0, 0, new SKSamplingOptions(SKFilterMode.Linear));
        }
        ct.ThrowIfCancellationRequested();
        using var image = SKImage.FromBitmap(clean);
        using var result = image.Encode(SKEncodedImageFormat.Webp, 88);
        return result == null ? null : new MemoryStream(result.ToArray(), writable: false);
    }
}

using ImgCs;

namespace Flint.Core.Tests;

/// <summary>
/// 测试图像工厂：用 ImgCs 生成合法测试图并读取产物尺寸/像素。
/// 测试侧与生产侧同库（imgcs 自有 1179 项测试覆盖编解码正确性），
/// 关键行为断言以结构（格式签名/尺寸）与像素值为主，避免仅凭"能解出来"自证。
/// </summary>
internal static class TestImageFactory
{
    /// <summary>构造整幅纯色 RGBA8 像素</summary>
    public static byte[] SolidRgba(int width, int height, byte r, byte g, byte b, byte a = 255)
    {
        var pixels = new byte[width * height * 4];
        for (var i = 0; i < pixels.Length; i += 4)
        {
            pixels[i] = r;
            pixels[i + 1] = g;
            pixels[i + 2] = b;
            pixels[i + 3] = a;
        }

        return pixels;
    }

    public static byte[] CreateSolidPng(int width, int height, byte r = 255, byte g = 0, byte b = 0, byte a = 255)
        => EncodePng(SolidRgba(width, height, r, g, b, a), width, height);

    public static byte[] CreateSolidJpeg(int width, int height, byte r = 0, byte g = 0, byte b = 255, int quality = 90)
        => EncodeJpeg(SolidRgba(width, height, r, g, b), width, height, quality);

    public static byte[] CreateSolidBmp(int width, int height, byte r = 0, byte g = 255, byte b = 0)
        => EncodeBmp(SolidRgba(width, height, r, g, b), width, height);

    public static byte[] CreateSolidGif(int width, int height, byte r = 255, byte g = 255, byte b = 0)
        => EncodeGif(SolidRgba(width, height, r, g, b), width, height);

    public static byte[] CreateSolidTiff(int width, int height, byte r = 128, byte g = 128, byte b = 128)
        => EncodeTiff(SolidRgba(width, height, r, g, b), width, height);

    public static byte[] EncodeJpeg(byte[] rgba, int width, int height, int quality = 85)
    {
        var capacity = ImageCodec.GetMaxEncodedSize(width, height, ImgCs.ImageFormat.Jpeg);
        var buffer = new byte[capacity];
        if (!ImageCodec.TryEncodeJpeg(rgba, width, height, width * 4,
                new JpegEncodeOptions { Quality = quality }, buffer, out var written, out var error))
        {
            throw new InvalidOperationException($"测试 JPEG 编码失败: {error}");
        }

        return buffer[..written];
    }

    public static byte[] EncodePng(byte[] rgba, int width, int height)
    {
        var capacity = ImageCodec.GetMaxEncodedSize(width, height, ImgCs.ImageFormat.Png);
        var buffer = new byte[capacity];
        if (!ImageCodec.TryEncodePng(rgba, width, height, width * 4,
                PngEncodeOptions.Default, buffer, out var written, out var error))
        {
            throw new InvalidOperationException($"测试 PNG 编码失败: {error}");
        }

        return buffer[..written];
    }

    public static byte[] EncodeBmp(byte[] rgba, int width, int height)
    {
        var capacity = ImageCodec.GetMaxEncodedSize(width, height, ImgCs.ImageFormat.Bmp);
        var buffer = new byte[capacity];
        if (!ImageCodec.TryEncodeBmp(rgba, width, height, width * 4,
                BmpEncodeOptions.Default, buffer, out var written, out var error))
        {
            throw new InvalidOperationException($"测试 BMP 编码失败: {error}");
        }

        return buffer[..written];
    }

    public static byte[] EncodeGif(byte[] rgba, int width, int height)
    {
        var capacity = ImageCodec.GetMaxEncodedSize(width, height, ImgCs.ImageFormat.Gif);
        var buffer = new byte[capacity];
        if (!ImageCodec.TryEncodeGif(rgba, width, height, width * 4,
                GifEncodeOptions.Default, buffer, out var written, out var error))
        {
            throw new InvalidOperationException($"测试 GIF 编码失败: {error}");
        }

        return buffer[..written];
    }

    public static byte[] EncodeTiff(byte[] rgba, int width, int height)
    {
        var capacity = ImageCodec.GetMaxEncodedSize(width, height, ImgCs.ImageFormat.Tiff);
        var buffer = new byte[capacity];
        if (!ImageCodec.TryEncodeTiff(rgba, width, height, width * 4,
                TiffEncodeOptions.Default, buffer, out var written, out var error))
        {
            throw new InvalidOperationException($"测试 TIFF 编码失败: {error}");
        }

        return buffer[..written];
    }

    /// <summary>读头信息（不解码整图），失败时抛异常让测试失败在源头</summary>
    public static ImageInfo ReadInfo(ReadOnlyMemory<byte> content)
    {
        if (!ImageCodec.TryReadInfo(content.Span, out var info, out var error))
        {
            throw new InvalidOperationException($"测试读取图像头信息失败: {error}");
        }

        return info;
    }

    public static (int Width, int Height) Dimensions(ReadOnlyMemory<byte> content)
    {
        var info = ReadInfo(content);
        return (info.Width, info.Height);
    }

    /// <summary>解码为 RGBA8（测试断言尺寸/像素用）</summary>
    public static byte[] Decode(ReadOnlyMemory<byte> content, out int width, out int height)
    {
        var info = ReadInfo(content);
        width = info.Width;
        height = info.Height;
        var pixels = new byte[width * height * 4];
        if (!ImageCodec.TryDecodeInto(content.Span, pixels, width * 4, out _, out var error))
        {
            throw new InvalidOperationException($"测试解码失败: {error}");
        }

        return pixels;
    }

    /// <summary>取解码后 (x, y) 像素</summary>
    public static (byte R, byte G, byte B, byte A) PixelAt(ReadOnlyMemory<byte> content, int x, int y)
    {
        var pixels = Decode(content, out var width, out _);
        var i = ((y * width) + x) * 4;
        return (pixels[i], pixels[i + 1], pixels[i + 2], pixels[i + 3]);
    }
}

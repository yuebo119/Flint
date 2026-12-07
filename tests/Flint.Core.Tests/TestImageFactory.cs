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

    /// <summary>EXIF Orientation=6（顺时针 90°）的 20x10 JPEG，左半红右半蓝（PIL 生成）</summary>
    public static byte[] ExifOrientation6Jpeg => Convert.FromBase64String(
        "/9j/4AAQSkZJRgABAQAAAQABAAD/4QAiRXhpZgAATU0AKgAAAAgAAQESAAMAAAABAAYAAAAAAAD/2wBDAAMCAgMCAgMDAwMEAwMEBQgFBQQEBQoHBwYIDAoMDAsKCwsNDhIQDQ4RDgsLEBYQERMUFRUVDA8XGBYUGBIUFRT/2wBDAQMEBAUEBQkFBQkUDQsNFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBT/wAARCAAKABQDASIAAhEBAxEB/8QAHwAAAQUBAQEBAQEAAAAAAAAAAAECAwQFBgcICQoL/8QAtRAAAgEDAwIEAwUFBAQAAAF9AQIDAAQRBRIhMUEGE1FhByJxFDKBkaEII0KxwRVS0fAkM2JyggkKFhcYGRolJicoKSo0NTY3ODk6Q0RFRkdISUpTVFVWV1hZWmNkZWZnaGlqc3R1dnd4eXqDhIWGh4iJipKTlJWWl5iZmqKjpKWmp6ipqrKztLW2t7i5usLDxMXGx8jJytLT1NXW19jZ2uHi4+Tl5ufo6erx8vP09fb3+Pn6/8QAHwEAAwEBAQEBAQEBAQAAAAAAAAECAwQFBgcICQoL/8QAtREAAgECBAQDBAcFBAQAAQJ3AAECAxEEBSExBhJBUQdhcRMiMoEIFEKRobHBCSMzUvAVYnLRChYkNOEl8RcYGRomJygpKjU2Nzg5OkNERUZHSElKU1RVVldYWVpjZGVmZ2hpanN0dXZ3eHl6goOEhYaHiImKkpOUlZaXmJmaoqOkpaanqKmqsrO0tba3uLm6wsPExcbHyMnK0tPU1dbX2Nna4uPk5ebn6Onq8vP09fb3+Pn6/9oADAMBAAIRAxEAPwD50ryHx5/yNd9/2z/9FrXr1eQ+PP8Aka77/tn/AOi1r7f6OP8AyVmJ/wCwaf8A6don9f8Aj5/yTGH/AOv8f/TdUwKKKK/0cP4IP//Z");

    /// <summary>CMYK JPEG（16x16，PIL 生成）。imgcs 明确不支持该色彩空间</summary>
    public static byte[] CmykJpeg => Convert.FromBase64String(
        "/9j/7gAOQWRvYmUAZAAAAAAA/9sAQwADAgIDAgIDAwMDBAMDBAUIBQUEBAUKBwcGCAwKDAwLCgsLDQ4SEA0OEQ4LCxAWEBETFBUVFQwPFxgWFBgSFBUU/8AAFAgAEAAQBEMRAE0RAFkRAEsRAP/EAB8AAAEFAQEBAQEBAAAAAAAAAAABAgMEBQYHCAkKC//EALUQAAIBAwMCBAMFBQQEAAABfQECAwAEEQUSITFBBhNRYQcicRQygZGhCCNCscEVUtHwJDNicoIJChYXGBkaJSYnKCkqNDU2Nzg5OkNERUZHSElKU1RVVldYWVpjZGVmZ2hpanN0dXZ3eHl6g4SFhoeIiYqSk5SVlpeYmZqio6Slpqeoqaqys7S1tre4ubrCw8TFxsfIycrS09TV1tfY2drh4uPk5ebn6Onq8fLz9PX29/j5+v/aAA4EQwBNAFkASwAAPwD9U6ZTK/VOiiiiiiiiiiiiv//Z");

    /// <summary>2 帧 APNG（20x10，PIL 生成）</summary>
    public static byte[] AnimatedPng => Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAABQAAAAKCAIAAAA7N+mxAAAACGFjVEwAAAACAAAAAPONk3AAAAAaZmNUTAAAAAAAAAAUAAAACgAAAAAAAAAAAAEACgAAqUMgngAAAB1JREFUeJxj/M+ADzAy4JNnYqAAMI1qJg0M0QADALoTAhN5BXf2AAAAGmZjVEwAAAABAAAAFAAAAAoAAAAAAAAAAAABAAoAADIwykoAAAAdZmRBVAAAAAJ4nGNk+M9ANmAiXyvDqGZSwRANbQB39AETzZFiFAAAAABJRU5ErkJggg==");

    /// <summary>2 帧动画 WebP（20x10，PIL 生成）</summary>
    public static byte[] AnimatedWebp => Convert.FromBase64String(
        "UklGRg4BAABXRUJQVlA4WAoAAAACAAAAEwAACQAAQU5JTQYAAAAAAAAAAABBTk1GgAAAAAAAAAAAABMAAAkAAGQAAAJWUDggaAAAAPAEAJ0BKhQACgA+MRSIQqIhIRgEACADBKALsvAYQD8AK0A/gGUAfoABo+N/6N9xDAD++urvkXlbX84QP/69H/+j9HjwlV//sZv/o/R48JVf//hZm8PBGrZH/+FmQ1d8J7w1fJmQAAAAQU5NRloAAAAAAAAAAAATAAAJAABkAAAAVlA4IEIAAACUAwCdASoUAAoAPjEUiEKDAIAAAGCUAOwB+AH6AAHGnA6N9xDAAP7Cw2///omdB0mP/omv//7hgATG7f/cJ8AAAAA=");

    /// <summary>100x60 四象限 PNG：左上红、右上绿、左下蓝、右下黄（PIL 生成）</summary>
    public static byte[] Quadrants100x60Png => Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAGQAAAA8CAIAAAAfXYiZAAAApUlEQVR4nO3awQ3EMAwEMSn99+xrIfOKDyArWAz01J650V456/l6wD8RKxArECsQKxArECsQKxArECsQKxArECsQKxArECsQKxArECsQKxArECsQKxArECsQKxArECsQK9iZGx9Wztm5j8sKxArECsQKxArECsQKxArECsQKxArECsQKxArECsQKxArECsQKxArECsQKxArECsQKxArECsQKxJr3fk3kBXR91sETAAAAAElFTkSuQmCC");

    /// <summary>读 GIF 的 NETSCAPE2.0 循环次数（0 = 无限），与生产实现同口径</summary>
    public static int ReadGifLoopCount(ReadOnlySpan<byte> data)
    {
        ReadOnlySpan<byte> marker = "NETSCAPE2.0"u8;
        var index = data.IndexOf(marker);
        if (index < 0)
        {
            return 0;
        }

        var p = index + marker.Length;
        if (p + 4 <= data.Length && data[p] == 0x03 && data[p + 1] == 0x01)
        {
            return data[p + 2] | (data[p + 3] << 8);
        }

        return 0;
    }
}

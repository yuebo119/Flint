// Flint 静态站点生成器
// 图像元数据适配层（ImgCs 迁移后补齐）：EXIF 方向与 ICC 保真。
//
// 迁移前 ImageSharp 的像素不动、EXIF 原样回写，浏览器按 Orientation 旋转显示；
// ImgCs 的 DecodeOptions.ApplyOrientation 只对 JPEG 声明能力位（见其
// CodecCapabilityTable），PNG/WebP 的 eXIf / EXIF 块既不参与转正，编码器也不回写。
// 两边叠加的后果：带方向的 PNG/WebP 既没有 EXIF 也没有转正像素，显示会侧躺。
// 这里按 EXIF 2.32 的 1..8 语义在像素层补齐，让产物在任何查看器里方向都正确。
//
// ICC 同理：ImageSharp 编码回写 ICC，ImgCs 编码器不写。广色域（Display P3 /
// Adobe RGB）源图丢掉 profile 后浏览器按 sRGB 解释，颜色会偏。这里在编码后的
// 字节流里补回 profile（JPEG APP2 / PNG iCCP）。只接受 RGB 色彩空间的 profile：
// CMYK profile 与解码得到的 sRGB 像素不匹配，回写只会制造更严重的偏色。
// WebP 的 ICC 需要 VP8X 容器与 flag 位，ImgCs 简单 WebP 编码器不写 VP8X，
// 插入风险高于收益，此处不处理（已在迁移说明中登记）。
//
// 所有函数都是尽力而为：结构不符或注入失败时返回原字节，不让图片处理失败。

using System.IO.Compression;
using ImgCs;
using ImgCs.Imaging;

using CsImageFormat = ImgCs.ImageFormat;

namespace Flint.Core.Assets;

/// <summary>
/// 图像元数据适配：EXIF 方向转正与编码后 ICC 注入。
/// </summary>
internal static class ImageMetadataSupport
{
    /// <summary>
    /// 读取需要 Flint 自己处理的 EXIF 方向。
    ///
    /// JPEG 交给 <see cref="DecodeOptions.ApplyOrientation"/>（ImgCs 唯一声明该能力的格式），
    /// 这里返回 1 避免二次旋转；GIF/BMP 不携带本层覆盖的元数据块，同样返回 1。
    /// </summary>
    public static int ReadOrientation(ReadOnlyMemory<byte> data, CsImageFormat format)
    {
        if (format is not (CsImageFormat.Png or CsImageFormat.Webp))
        {
            return 1;
        }

        return ImageCodec.TryReadMetadata(data, out var metadata, out _) ? metadata.Orientation : 1;
    }

    /// <summary>
    /// 按 EXIF Orientation（2..8）重排像素。orientation 为 1 时返回原像素的副本
    ///（调用方只在 2..8 时调用，避免正常路径的无谓复制）。5..8 会交换宽高（转置形态）。
    /// </summary>
    public static byte[] ApplyOrientation(
        ReadOnlySpan<byte> pixels,
        int width,
        int height,
        int orientation,
        out int outWidth,
        out int outHeight)
    {
        if (orientation is < 2 or > 8)
        {
            outWidth = width;
            outHeight = height;
            return pixels.ToArray();
        }

        var (rotate, flipHorizontal, flipVertical) = orientation switch
        {
            2 => (0, true, false),
            3 => (180, false, false),
            4 => (0, false, true),
            5 => (90, true, false),
            6 => (90, false, false),
            7 => (90, false, true),
            _ => (270, false, false),
        };

        var targetWidth = rotate is 90 or 270 ? height : width;
        var targetHeight = rotate is 90 or 270 ? width : height;
        var target = new byte[checked((long)targetWidth * targetHeight * 4)];

        if (!ImageOps.Transform(
                new ImageView(pixels, width, height, width * 4),
                target,
                targetWidth * 4,
                new TransformOptions
                {
                    RotateDegrees = rotate,
                    FlipHorizontal = flipHorizontal,
                    FlipVertical = flipVertical,
                },
                out _,
                out _,
                out var error))
        {
            throw new InvalidOperationException($"EXIF 方向校正失败: {error}");
        }

        outWidth = targetWidth;
        outHeight = targetHeight;
        return target;
    }

    /// <summary>
    /// 取源 ICC profile，只返回可用于 RGB 像素的 profile（色彩空间 "RGB "）。
    /// 无 profile、CMYK/灰度 profile、结构不完整时返回空。
    /// </summary>
    public static ReadOnlyMemory<byte> ReadRgbIccProfile(ReadOnlyMemory<byte> data, CsImageFormat format)
    {
        // 只处理能注入的容器（JPEG APP2 / PNG iCCP）；WebP 的 ICCP 需要 VP8X 容器，跳过读取
        if (format is not (CsImageFormat.Png or CsImageFormat.Jpeg))
        {
            return ReadOnlyMemory<byte>.Empty;
        }

        if (!ImageCodec.TryReadMetadata(data, out var metadata, out _) || !metadata.HasIccProfile)
        {
            return ReadOnlyMemory<byte>.Empty;
        }

        var profile = metadata.IccProfile;
        // ICC 头：offset 16..20 是 data colour space，offset 36..40 是 'acsp' 签名。
        if (profile.Length < 128 ||
            !profile.Span.Slice(16, 4).SequenceEqual("RGB "u8) ||
            !profile.Span.Slice(36, 4).SequenceEqual("acsp"u8))
        {
            return ReadOnlyMemory<byte>.Empty;
        }

        return profile;
    }

    /// <summary>
    /// 把 ICC 注入编码后的字节（JPEG APP2 / PNG iCCP）。失败或格式不支持时原样返回。
    /// </summary>
    public static byte[] InjectIccProfile(byte[] encoded, string mediaType, ReadOnlySpan<byte> icc)
    {
        if (icc.Length < 128)
        {
            return encoded;
        }

        try
        {
            return mediaType switch
            {
                "image/jpeg" => InjectJpegIcc(encoded, icc),
                "image/png" => InjectPngIcc(encoded, icc),
                _ => encoded,
            };
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // 注入是增强项：结构异常时保留原始编码结果，不影响构建
            return encoded;
        }
    }

    private static byte[] InjectJpegIcc(byte[] jpeg, ReadOnlySpan<byte> icc)
    {
        if (jpeg.Length < 2 || jpeg[0] != 0xFF || jpeg[1] != 0xD8)
        {
            return jpeg;
        }

        // APP2 段：长度字段 2B（含自身）+ "ICC_PROFILE\0"(12B) + 序号/总数(2B) + profile
        const int Header = 12 + 2;
        const int MaxSegmentPayload = 65533 - Header;
        var chunks = (icc.Length + MaxSegmentPayload - 1) / MaxSegmentPayload;
        if (chunks > 255)
        {
            return jpeg;
        }

        var output = new byte[jpeg.Length + icc.Length + (chunks * (Header + 4))];
        var position = 0;
        output[position++] = 0xFF;
        output[position++] = 0xD8;

        for (var i = 0; i < chunks; i++)
        {
            var offset = i * MaxSegmentPayload;
            var length = Math.Min(MaxSegmentPayload, icc.Length - offset);
            // 段长度包含长度字段自身 2 字节，漏加会把 profile 尾部截断
            var segmentLength = 2 + Header + length;
            output[position++] = 0xFF;
            output[position++] = 0xE2;
            output[position++] = (byte)(segmentLength >> 8);
            output[position++] = (byte)segmentLength;
            "ICC_PROFILE\0"u8.CopyTo(output.AsSpan(position));
            position += 12;
            output[position++] = (byte)(i + 1);
            output[position++] = (byte)chunks;
            icc.Slice(offset, length).CopyTo(output.AsSpan(position));
            position += length;
        }

        jpeg.AsSpan(2).CopyTo(output.AsSpan(position));
        return output;
    }

    private static byte[] InjectPngIcc(byte[] png, ReadOnlySpan<byte> icc)
    {
        ReadOnlySpan<byte> signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        if (png.Length < 33 || !png.AsSpan(0, 8).SequenceEqual(signature))
        {
            return png;
        }

        // IHDR 固定为签名后的第一个 chunk：8 + 4(len) + 4(type) + 13 + 4(crc)
        const int AfterIhdr = 8 + 25;
        if (png.Length < AfterIhdr ||
            !png.AsSpan(12, 4).SequenceEqual("IHDR"u8))
        {
            return png;
        }

        byte[] compressed;
        using (var stream = new MemoryStream())
        {
            using (var zlib = new ZLibStream(stream, CompressionLevel.SmallestSize, leaveOpen: true))
            {
                zlib.Write(icc);
            }

            compressed = stream.ToArray();
        }

        var chunkDataLength = 4 + 1 + compressed.Length; // "ICC"\0 + 压缩方法(0) + profile
        var chunk = new byte[4 + 4 + chunkDataLength + 4];
        WriteBigEndian(chunk.AsSpan(0, 4), (uint)chunkDataLength);
        "iCCP"u8.CopyTo(chunk.AsSpan(4));
        "ICC"u8.CopyTo(chunk.AsSpan(8));
        chunk[11] = 0; // profile name 终止符
        chunk[12] = 0; // 压缩方法：zlib
        compressed.CopyTo(chunk.AsSpan(13));
        var crc = Crc32(chunk.AsSpan(4, 4 + chunkDataLength));
        WriteBigEndian(chunk.AsSpan(8 + chunkDataLength), crc);

        var output = new byte[png.Length + chunk.Length];
        png.AsSpan(0, AfterIhdr).CopyTo(output);
        chunk.CopyTo(output.AsSpan(AfterIhdr));
        png.AsSpan(AfterIhdr).CopyTo(output.AsSpan(AfterIhdr + chunk.Length));
        return output;
    }

    private static void WriteBigEndian(Span<byte> destination, uint value)
    {
        destination[0] = (byte)(value >> 24);
        destination[1] = (byte)(value >> 16);
        destination[2] = (byte)(value >> 8);
        destination[3] = (byte)value;
    }

    private static readonly uint[] CrcTable = BuildCrcTable();

    private static uint[] BuildCrcTable()
    {
        var table = new uint[256];
        for (uint n = 0; n < 256; n++)
        {
            var c = n;
            for (var k = 0; k < 8; k++)
            {
                c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            }

            table[n] = c;
        }

        return table;
    }

    private static uint Crc32(ReadOnlySpan<byte> data)
    {
        var crc = 0xFFFFFFFFu;
        foreach (var value in data)
        {
            crc = CrcTable[(crc ^ value) & 0xFF] ^ (crc >> 8);
        }

        return crc ^ 0xFFFFFFFFu;
    }
}

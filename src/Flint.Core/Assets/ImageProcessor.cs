// Flint 静态站点生成器
// 图像处理器实现 - 基于 ImgCs 库（MIT，NativeAOT，纯托管）

using System.Buffers;
using System.Diagnostics;
using System.Security.Cryptography;
using Flint.Core.Abstractions;
using Flint.Core.Models;
using ImgCs;
using ImgCs.Imaging;

// 使用别名解决类型冲突
using CoreImageFormat = Flint.Core.Models.ImageFormat;
using CoreImageInfo = Flint.Core.Abstractions.ImageInfo;
using CoreResizeMode = Flint.Core.Models.ResizeMode;
using CsImageFormat = ImgCs.ImageFormat;
using ImgResizeMode = ImgCs.Imaging.ResizeMode;

namespace Flint.Core.Assets;

/// <summary>
/// 图像处理器实现
/// 支持图像缩放、裁剪、旋转、格式转换和响应式图像生成
/// </summary>
/// <remarks>
/// 2026-12-07 由 SixLabors.ImageSharp 3.1.12 迁移到 ImgCs 0.1.0：
/// 解除 Six Labors Split License 构建期许可校验与 3.1.12 的 6 条安全公告
/// 攻击面（详见 THIRD-PARTY-NOTICES 历史）。imgcs 是 span 进 span 出的
/// 无状态 API，本类负责解码缓冲租借、五模式缩放映射与编码容量管理。
/// </remarks>
public sealed class ImageProcessor : IImageProcessor
{
    /// <summary>
    /// 默认响应式图像宽度
    /// </summary>
    private static readonly int[] DefaultResponsiveWidths = [320, 640, 768, 1024, 1280, 1920];

    /// <summary>
    /// 处理图像
    /// </summary>
    /// <param name="image">图像资源</param>
    /// <param name="options">处理选项</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>处理后的资源</returns>
    public ValueTask<ProcessedAsset> ProcessAsync(
        AssetFile image,
        ImageProcessingOptions options,
        CancellationToken cancellationToken = default)
    {
        var stopwatch = Stopwatch.StartNew();
        cancellationToken.ThrowIfCancellationRequested();

        var sourceFormat = DetectWhitelistedFormat(image.Content.Span, image.SourcePath);
        var outputFormat = ResolveOutputFormat(options.OutputFormat, image.Extension);
        var noResize = options.Width is null && options.Height is null;

        // 源元数据一次读取，编码侧交给 imgcs 按容器规范写回（只保留 RGB ICC）。
        // 方向不在这里处理：0.3.0 起解码器的 ApplyOrientation 覆盖 JPEG/PNG/WebP，
        // 像素在解码时转正，EXIF 不写回，不会出现二次旋转。
        var metadata = ReadWritableMetadata(image.Content);

        byte[]? content = null;
        string mediaType = "";
        string extension = "";
        AnimationFrame? firstFrame = null;
        var canvasWidth = 0;
        var canvasHeight = 0;

        // 动画容器（GIF / APNG / 动画 WebP）：
        // - 原格式且无尺寸变换：直通原字节，保留动画（免一次解码 + 编码）
        // - 同格式且有变换：逐帧变换后按容器重新编码（imgcs 0.2.0 起三种都支持）
        // - 转其他格式：取首帧走静态路径
        // 先用头信息的 FrameCount 判定：TryEnumerateFrames 对静态图会完整解码一次，
        // 不判会与 ProcessStatic 的解码重复。读头失败时退回枚举，避免漏掉动画。
        var hasAnimation = sourceFormat is CsImageFormat.Gif or CsImageFormat.Png or CsImageFormat.Webp
            && (!ImageCodec.TryReadInfo(image.Content.Span, out var headerInfo, out _)
                || headerInfo.FrameCount > 1);
        if (hasAnimation)
        {
            var frames = new List<AnimationFrame>();
            if (ImageCodec.TryEnumerateFrames(image.Content.Span, frames, out var canvas, out _)
                && frames.Count > 1)
            {
                canvasWidth = canvas.Width;
                canvasHeight = canvas.Height;

                if (noResize && outputFormat == sourceFormat)
                {
                    content = image.Content.ToArray();
                    (mediaType, extension) = FormatMedia(sourceFormat);
                }
                else if (outputFormat == sourceFormat)
                {
                    content = TryEncodeAnimated(
                        image.Content, frames, canvas, sourceFormat, options, metadata, cancellationToken);
                    if (content is not null)
                    {
                        (mediaType, extension) = FormatMedia(sourceFormat);
                    }
                }

                if (content is null)
                {
                    firstFrame = frames[0];
                }
            }
        }

        if (content is null)
        {
            (content, mediaType, extension) = ProcessStatic(
                image.Content, sourceFormat, options, image.Extension, metadata, cancellationToken,
                firstFrame, canvasWidth, canvasHeight);
        }

        stopwatch.Stop();

        // 计算哈希
        var contentHash = ComputeHash(content);
        var integrity = ComputeSriHash(content);

        // 生成输出路径
        var outputPath = GenerateOutputPath(image.SourcePath, extension);
        var fingerprintedPath = GenerateFingerprintedPath(outputPath, contentHash);

        return new ValueTask<ProcessedAsset>(new ProcessedAsset
        {
            OutputPath = outputPath,
            MediaType = mediaType,
            Content = content,
            ContentHash = contentHash,
            Integrity = integrity,
            FingerprintedPath = fingerprintedPath,
            SourcePath = image.SourcePath,
            ProcessingTime = stopwatch.Elapsed,
            OriginalSize = image.Content.Length,
            IsMinified = false
        });
    }

    /// <summary>
    /// 生成响应式图像
    /// </summary>
    /// <param name="image">图像资源</param>
    /// <param name="widths">目标宽度列表</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>不同尺寸的图像列表</returns>
    public async ValueTask<IReadOnlyList<ProcessedAsset>> GenerateResponsiveAsync(
        AssetFile image,
        int[] widths,
        CancellationToken cancellationToken = default)
    {
        // 使用默认宽度（如果未指定）
        var targetWidths = widths.Length > 0 ? widths : DefaultResponsiveWidths;

        // 只读头信息获取原始宽度（不解码整图）。ApplyOrientation 生效时
        // TryReadInfo 返回输出坐标系尺寸（方向 5..8 已按显示坐标宽高互换），
        // 响应式宽度直接按此计算，不再叠加 Flint 侧的互换。
        var decodeOptions = new DecodeOptions { ApplyOrientation = true };
        var format = DetectWhitelistedFormat(image.Content.Span, image.SourcePath);
        if (!ImageCodec.TryReadInfo(image.Content.Span, out var info, out var infoError, decodeOptions))
        {
            throw CreateDecodeError(infoError, format);
        }

        var originalWidth = info.Width;

        // 过滤掉非正值与大于原始宽度的目标宽度（0/负宽度使缩放内核报 InvalidArgument，
        // 整批响应式图失败）
        var validWidths = targetWidths.Where(w => w > 0 && w <= originalWidth).ToArray();

        // 如果没有有效宽度，至少保留原始尺寸
        if (validWidths.Length == 0)
        {
            validWidths = [originalWidth];
        }

        var results = new List<ProcessedAsset>(validWidths.Length);

        foreach (var width in validWidths)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var options = new ImageProcessingOptions
            {
                Width = width,
                ResizeMode = CoreResizeMode.Fit,
                OutputFormat = CoreImageFormat.Original,
                Quality = 85
            };

            var processed = await ProcessAsync(image, options, cancellationToken);

            // 修改输出路径以包含宽度后缀
            var pathWithWidth = InsertWidthSuffix(processed.OutputPath, width);
            var fingerprintedWithWidth = processed.FingerprintedPath != null
                ? InsertWidthSuffix(processed.FingerprintedPath, width)
                : null;

            results.Add(new ProcessedAsset
            {
                OutputPath = pathWithWidth,
                MediaType = processed.MediaType,
                Content = processed.Content,
                ContentHash = processed.ContentHash,
                Integrity = processed.Integrity,
                FingerprintedPath = fingerprintedWithWidth,
                SourcePath = processed.SourcePath,
                ProcessingTime = processed.ProcessingTime,
                OriginalSize = processed.OriginalSize,
                IsMinified = processed.IsMinified
            });
        }

        return results;
    }

    /// <summary>
    /// 获取图像信息
    /// </summary>
    /// <param name="image">图像资源</param>
    /// <returns>图像信息</returns>
    public CoreImageInfo GetImageInfo(AssetFile image)
    {
        // TryReadInfo 只解析头信息，不完整解码
        if (!ImageCodec.TryReadInfo(image.Content.Span, out var info, out var error))
        {
            throw new InvalidOperationException($"无法识别图像格式: {image.SourcePath} ({error})");
        }

        return new CoreImageInfo
        {
            Width = info.Width,
            Height = info.Height,
            Format = info.Format.ToString().ToUpperInvariant(),
            // imgcs 按源数据实际是否携带 alpha 通道/透明索引报告，比旧实现
            // 「PNG/WEBP/GIF 一律 true」的按格式猜测更准确
            HasAlpha = info.HasAlpha,
            // 解码输出为 RGBA8 布局（每通道 info.BitsPerChannel 位）。旧实现的
            // ImageSharp PixelType.BitsPerPixel 语义按同口径换算；Flint 生产
            // 代码无读取点，仅保持字段契约
            BitsPerPixel = info.BitsPerChannel * 4
        };
    }

    /// <summary>
    /// 白名单格式探测。
    ///
    /// Flint 只处理 png/jpeg/gif/webp/bmp（与 AssetFile.GetAssetType 的图像
    /// 扩展名一致；svg 是文本，不走此路径）。imgcs 支持 13 种格式，其中
    /// TIFF/QOI/TGA/PBM/ICO/CUR/ANI/EXR 是 Flint 从不使用的解码器，这里显式
    /// 拒绝以保持攻击面与历史行为一致。
    /// </summary>
    private static CsImageFormat DetectWhitelistedFormat(ReadOnlySpan<byte> content, string sourcePath)
    {
        var format = ImageCodec.DetectFormat(content);
        if (format is not (CsImageFormat.Png or CsImageFormat.Jpeg or CsImageFormat.Gif
            or CsImageFormat.Webp or CsImageFormat.Bmp))
        {
            throw new InvalidOperationException(
                $"不支持的图像格式（仅允许 png/jpeg/gif/webp/bmp）：{format} ({sourcePath})");
        }

        return format;
    }

    /// <summary>
    /// 读取源中需要写回的元数据：只保留 ICC 且必须是 RGB 色彩空间。
    /// EXIF/XMP 不写回——方向已由解码器固化进像素（再写 EXIF 会二次旋转），
    /// 其余标签对站点展示无价值且携带定位隐私；ICC 决定广色域源的颜色解释，
    /// 丢失会让浏览器按 sRGB 处理而偏色。CMYK/灰度 profile 与 RGB 像素不匹配，
    /// 写回只会制造更严重的偏色，同样丢弃。快照引用输入缓冲，读头不解压 ICC。
    /// </summary>
    internal static ImageMetadata ReadWritableMetadata(ReadOnlyMemory<byte> content)
    {
        if (!ImageCodec.TryReadMetadata(content, out var metadata, out _) || !metadata.HasIccProfile)
        {
            return ImageMetadata.Empty;
        }

        var profile = ImageCodec.ReadIccProfileInfo(metadata.IccProfile.Span);
        return profile is { IsValid: true, ColorSpace: IccColorSpace.Rgb }
            ? new ImageMetadata(metadata.IccProfile, ReadOnlyMemory<byte>.Empty, ReadOnlyMemory<byte>.Empty, 1)
            : ImageMetadata.Empty;
    }

    /// <summary>
    /// 静态图像处理：解码 → 变换 → 编码。解码与变换缓冲走 ArrayPool，
    /// 编码结果拷贝为独立 byte[] 返回（ProcessedAsset 长期持有）。
    /// </summary>
    private static (byte[] Content, string MediaType, string Extension) ProcessStatic(
        ReadOnlyMemory<byte> content,
        CsImageFormat sourceFormat,
        ImageProcessingOptions options,
        string originalExtension,
        ImageMetadata metadata,
        CancellationToken cancellationToken,
        AnimationFrame? firstFrame = null,
        int canvasWidth = 0,
        int canvasHeight = 0)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var span = content.Span;
        // 方向由解码器转正：0.3.0 起 JPEG（APP1）、PNG（eXIf）、WebP（EXIF）都声明
        // Orientation 能力，解码输出即显示坐标系，宽高在 5..8 时已互换。
        // 解码器同时按块级检查取消令牌。动画首帧是已合成的整画布，无需再转。
        var decodeOptions = new DecodeOptions
        {
            ApplyOrientation = firstFrame is null,
            CancellationToken = cancellationToken,
        };

        int sourceWidth;
        int sourceHeight;
        byte[]? sourceBuffer = null;
        byte[]? targetBuffer = null;
        // 无损源（WebP VP8L 等）：输出 WebP 且未显式指定格式时保持无损，
        // 否则有损重编码会把 644 B 的无损图放大到 2872 B（+346%）并丢质量。
        var sourceLossless = false;
        try
        {
            ReadOnlyMemory<byte> sourcePixelsMemory;
            if (firstFrame is { } frame)
            {
                // 动画格式的有变换路径：首帧像素已是合成后的 RGBA8 整画布
                sourceWidth = canvasWidth;
                sourceHeight = canvasHeight;
                sourcePixelsMemory = frame.Pixels;
            }
            else
            {
                if (!ImageCodec.TryReadInfo(span, out var info, out var infoError, decodeOptions))
                {
                    throw CreateDecodeError(infoError, sourceFormat);
                }

                sourceWidth = info.Width;
                sourceHeight = info.Height;
                sourceLossless = info.IsLossless;
                var sourceBytes = checked((long)sourceWidth * sourceHeight * 4);
                if (sourceBytes > int.MaxValue)
                {
                    throw new InvalidOperationException($"图像尺寸过大: {sourceWidth}x{sourceHeight}");
                }

                sourceBuffer = ArrayPool<byte>.Shared.Rent((int)sourceBytes);
                if (!ImageCodec.TryDecodeInto(
                        span, sourceBuffer.AsSpan(0, (int)sourceBytes), sourceWidth * 4,
                        out _, out var decodeError, decodeOptions))
                {
                    throw CreateDecodeError(decodeError, sourceFormat);
                }

                sourcePixelsMemory = sourceBuffer.AsMemory(0, (int)sourceBytes);
            }

            var sourcePixels = sourcePixelsMemory.Span;

            // 目标尺寸：两维都给时不按比例（Stretch 拉伸），单维按比例
            var (targetWidth, targetHeight) = CalculateTargetSize(
                sourceWidth, sourceHeight, options.Width, options.Height, options.ResizeMode);

            ReadOnlySpan<byte> outputPixels;
            int outputWidth;
            int outputHeight;

            if (targetWidth == sourceWidth && targetHeight == sourceHeight)
            {
                outputPixels = sourcePixels;
                outputWidth = sourceWidth;
                outputHeight = sourceHeight;
            }
            else
            {
                var targetBytes = checked((long)targetWidth * targetHeight * 4);
                if (targetBytes > int.MaxValue)
                {
                    throw new InvalidOperationException($"目标图像尺寸过大: {targetWidth}x{targetHeight}");
                }

                targetBuffer = ArrayPool<byte>.Shared.Rent((int)targetBytes);
                var targetPixels = targetBuffer.AsSpan(0, (int)targetBytes);
                var mode = MapResizeMode(options.ResizeMode);

                // imgcs 的 Fit 是等比装入目标框、空白处填 0（透明），与 ImageSharp
                // 的 Pad + PadColor.Transparent 语义一致；目标尺寸已等比时 Fit 直接
                // 精确缩放，与 ImageSharp 的 Max 退化路径等价。
                if (!ImageOps.ResizeToMode(
                        new ImageView(sourcePixels, sourceWidth, sourceHeight, sourceWidth * 4),
                        targetPixels,
                        targetWidth,
                        targetHeight,
                        targetWidth * 4,
                        mode,
                        ResizeOptions.Default,
                        out _,
                        out _,
                        out var resizeError))
                {
                    throw new InvalidOperationException($"图像缩放失败: {resizeError}");
                }

                outputPixels = targetPixels;
                outputWidth = targetWidth;
                outputHeight = targetHeight;
            }

            return EncodeStatic(
                outputPixels, outputWidth, outputHeight, options.OutputFormat, options.Quality,
                originalExtension, metadata,
                // 只有尺寸未变且未显式指定输出格式时才保持无损：缩放属于重编码，
                // 按质量参数有损输出才不会让响应式档位体积失控。
                keepLossless: sourceLossless
                    && options.OutputFormat == CoreImageFormat.Original
                    && outputWidth == sourceWidth
                    && outputHeight == sourceHeight);
        }
        finally
        {
            if (targetBuffer is not null)
            {
                ArrayPool<byte>.Shared.Return(targetBuffer);
            }

            if (sourceBuffer is not null)
            {
                ArrayPool<byte>.Shared.Return(sourceBuffer);
            }
        }
    }

    /// <summary>
    /// <summary>
    /// 同格式动画重建：逐帧按目标尺寸变换后按容器重新编码。
    /// 循环次数取源容器（GIF NETSCAPE2.0 / APNG acTL / WebP ANIM），由
    /// TryReadAnimationInfo 统一读取；返回 null 表示输入不是多帧动画。
    /// </summary>
    private static byte[]? TryEncodeAnimated(
        ReadOnlyMemory<byte> content,
        List<AnimationFrame> frames,
        ImgCs.ImageInfo canvas,
        CsImageFormat format,
        ImageProcessingOptions options,
        in ImageMetadata metadata,
        CancellationToken cancellationToken)
    {
        if (frames.Count <= 1)
        {
            return null;
        }

        var (targetWidth, targetHeight) = CalculateTargetSize(
            canvas.Width, canvas.Height, options.Width, options.Height, options.ResizeMode);
        var needsResize = targetWidth != canvas.Width || targetHeight != canvas.Height;

        var encodedFrames = new AnimationFrame[frames.Count];
        var rented = new List<byte[]>(needsResize ? frames.Count : 0);
        try
        {
            for (var i = 0; i < frames.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var frame = frames[i];

                if (!needsResize)
                {
                    encodedFrames[i] = frame;
                    continue;
                }

                var targetBytes = checked((long)targetWidth * targetHeight * 4);
                if (targetBytes > int.MaxValue)
                {
                    throw new InvalidOperationException($"目标图像尺寸过大: {targetWidth}x{targetHeight}");
                }

                var buffer = ArrayPool<byte>.Shared.Rent((int)targetBytes);
                rented.Add(buffer);
                var target = buffer.AsSpan(0, (int)targetBytes);
                if (!ImageOps.ResizeToMode(
                        new ImageView(frame.Pixels.Span, canvas.Width, canvas.Height, canvas.Width * 4),
                        target,
                        targetWidth,
                        targetHeight,
                        targetWidth * 4,
                        MapResizeMode(options.ResizeMode),
                        ResizeOptions.Default,
                        out _,
                        out _,
                        out var resizeError))
                {
                    throw new InvalidOperationException($"动画帧缩放失败: {resizeError}");
                }

                encodedFrames[i] = new AnimationFrame(
                    buffer.AsMemory(0, (int)targetBytes),
                    frame.DelayMilliseconds,
                    0,
                    0,
                    targetWidth,
                    targetHeight);
            }

            var loopCount = ImageCodec.TryReadAnimationInfo(content.Span, out var animationInfo, out _)
                ? animationInfo.LoopCount
                : 0;
            var quality = Math.Clamp(options.Quality, 1, 100);

            byte[] output;
            int written;
            EncodeError encodeError;
            switch (format)
            {
                case CsImageFormat.Gif:
                    output = new byte[ImageCodec.GetMaxEncodedSizeGifFrames(targetWidth, targetHeight, frames.Count)];
                    if (!ImageCodec.TryEncodeGifFrames(
                            encodedFrames, targetWidth, targetHeight,
                            new GifAnimationEncodeOptions { LoopCount = loopCount },
                            output, out written, out encodeError))
                    {
                        throw new InvalidOperationException($"动画 GIF 编码失败: {encodeError}");
                    }

                    break;

                case CsImageFormat.Png:
                    output = new byte[ImageCodec.GetMaxEncodedSizePngFrames(targetWidth, targetHeight, frames.Count)];
                    if (!ImageCodec.TryEncodePngFrames(
                            encodedFrames, targetWidth, targetHeight,
                            new ApngEncodeOptions { LoopCount = loopCount, Metadata = metadata },
                            output, out written, out encodeError))
                    {
                        throw new InvalidOperationException($"动画 APNG 编码失败: {encodeError}");
                    }

                    break;

                case CsImageFormat.Webp:
                    output = new byte[ImageCodec.GetMaxEncodedSizeWebpFrames(targetWidth, targetHeight, frames.Count)];
                    if (!ImageCodec.TryEncodeWebpFrames(
                            encodedFrames, targetWidth, targetHeight,
                            new WebpAnimationEncodeOptions
                            {
                                LoopCount = loopCount,
                                Quality = quality,
                                Metadata = metadata,
                            },
                            output, out written, out encodeError))
                    {
                        throw new InvalidOperationException($"动画 WebP 编码失败: {encodeError}");
                    }

                    break;

                default:
                    return null;
            }

            return output.AsSpan(0, written).ToArray();
        }
        finally
        {
            foreach (var buffer in rented)
            {
                ArrayPool<byte>.Shared.Return(buffer);
            }
        }
    }

    /// <summary>格式 → (媒体类型, 扩展名)；动画直通路径使用</summary>
    private static (string MediaType, string Extension) FormatMedia(CsImageFormat format) => format switch
    {
        CsImageFormat.Png => ("image/png", ".png"),
        CsImageFormat.Gif => ("image/gif", ".gif"),
        CsImageFormat.Webp => ("image/webp", ".webp"),
        CsImageFormat.Jpeg => ("image/jpeg", ".jpg"),
        CsImageFormat.Bmp => ("image/bmp", ".bmp"),
        _ => ("application/octet-stream", "")
    };

    /// <summary>
    /// 解码错误映射。JPEG 的能力边界（算术编码、12 位等）给出可操作提示；
    /// CMYK/YCCK 自 imgcs 0.2.0 起支持（ADR-033）。取消由解码器的块级检查返回
    /// <see cref="DecodeError.Cancelled"/>，映射为 <see cref="OperationCanceledException"/>，
    /// 让调用方的取消语义不被误报成构建错误。
    /// </summary>
    private static Exception CreateDecodeError(DecodeError error, CsImageFormat format) => error switch
    {
        DecodeError.Cancelled => new OperationCanceledException(),
        DecodeError.UnsupportedFeature when format == CsImageFormat.Jpeg =>
            new InvalidOperationException(
                "JPEG 变体不受支持（算术编码、12 位等）：请先转换为基线或渐进式 8 位 JPEG"),
        _ => new InvalidOperationException($"图像读取或解码失败: {error}"),
    };

    /// <summary>
    /// 缩放模式映射：Fit/Pad 都映射到 imgcs 的 Fit（等比装入目标框并居中，
    /// 空白填透明）——Flint 的 Pad 历史语义就是 PadColor.Transparent，
    /// 而 Fit 在目标尺寸已等比时退化为精确缩放。
    /// </summary>
    private static ImgResizeMode MapResizeMode(CoreResizeMode mode) => mode switch
    {
        CoreResizeMode.Fit => ImgResizeMode.Fit,
        CoreResizeMode.Fill => ImgResizeMode.Fill,
        CoreResizeMode.Crop => ImgResizeMode.Crop,
        CoreResizeMode.Pad => ImgResizeMode.Fit,
        CoreResizeMode.Stretch => ImgResizeMode.Stretch,
        _ => ImgResizeMode.Fit
    };

    /// <summary>
    /// 计算目标尺寸
    /// </summary>
    private static (int Width, int Height) CalculateTargetSize(
        int originalWidth,
        int originalHeight,
        int? targetWidth,
        int? targetHeight,
        CoreResizeMode mode)
    {
        // 如果两个尺寸都指定了
        if (targetWidth.HasValue && targetHeight.HasValue)
        {
            return (targetWidth.Value, targetHeight.Value);
        }

        // 只指定宽度，按比例计算高度
        if (targetWidth.HasValue)
        {
            var ratio = (double)targetWidth.Value / originalWidth;
            return (targetWidth.Value, Math.Max(1, (int)Math.Round(originalHeight * ratio)));
        }

        // 只指定高度，按比例计算宽度
        if (targetHeight.HasValue)
        {
            var ratio = (double)targetHeight.Value / originalHeight;
            return (Math.Max(1, (int)Math.Round(originalWidth * ratio)), targetHeight.Value);
        }

        // 都没指定，保持原始尺寸
        return (originalWidth, originalHeight);
    }

    /// <summary>
    /// 编码图像。容量按 imgcs 的 GetMaxEncodedSize 上界预分配；
    /// 输出裁剪到实际写入长度。ICC 由编码器按容器规范写回，EXIF 不写
    /// （方向已随像素固化），不在此重复处理。
    /// </summary>
    private static (byte[] Content, string MediaType, string Extension) EncodeStatic(
        ReadOnlySpan<byte> pixels,
        int width,
        int height,
        CoreImageFormat format,
        int quality,
        string originalExtension,
        in ImageMetadata metadata,
        bool keepLossless)
    {
        var stride = width * 4;
        var effectiveFormat = format == CoreImageFormat.Original
            ? GetFormatFromExtension(originalExtension)
            : MapOutputFormat(format);

        return effectiveFormat switch
        {
            CsImageFormat.Jpeg => EncodeJpeg(pixels, width, height, stride, quality, metadata),
            CsImageFormat.Png => EncodePng(pixels, width, height, stride, metadata),
            // AVIF 已在 MapOutputFormat 回退为 WebP
            CsImageFormat.Webp when keepLossless => EncodeWebpLossless(pixels, width, height, stride, metadata),
            CsImageFormat.Webp => EncodeWebpLossy(pixels, width, height, stride, quality, metadata),
            // GIF 容器没有 ICC/EXIF 标准位，无元数据可写
            CsImageFormat.Gif => EncodeGif(pixels, width, height, stride),
            _ => EncodeJpeg(pixels, width, height, stride, quality, metadata)
        };
    }

    private static (byte[] Content, string MediaType, string Extension) EncodeJpeg(
        ReadOnlySpan<byte> pixels, int width, int height, int stride, int quality,
        in ImageMetadata metadata)
    {
        // 固定 4:4:4：imgcs 0.2.0 的 4:2:0 色度路径在重编码上仍明显弱于基线
        // （PIL 标准解码：JPEG 源纯色 31-47dB vs 基线 50-99dB，棋盘 22.3 vs 43.2）。
        // 4:4:4 下照片 PSNR 与基线持平（46.2 对 46.3dB），体积高约 5%（740 vs 705KB）
        var options = new JpegEncodeOptions
        {
            Quality = Math.Clamp(quality, 1, 100),
            Sampling = JpegSampling.Ycbcr444,
            Metadata = metadata,
        };
        var capacity = ImageCodec.GetMaxEncodedSize(width, height, CsImageFormat.Jpeg);
        var buffer = ArrayPool<byte>.Shared.Rent(capacity);
        try
        {
            if (!ImageCodec.TryEncodeJpeg(pixels, width, height, stride, options, buffer, out var written, out var error))
            {
                throw new InvalidOperationException($"JPEG 编码失败: {error}");
            }

            return (buffer.AsSpan(0, written).ToArray(), "image/jpeg", ".jpg");
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    private static (byte[] Content, string MediaType, string Extension) EncodePng(
        ReadOnlySpan<byte> pixels, int width, int height, int stride, in ImageMetadata metadata)
    {
        var options = new PngEncodeOptions
        {
            CompressionLevel = PngCompressionLevel.Best,
            Metadata = metadata,
        };
        var capacity = ImageCodec.GetMaxEncodedSize(width, height, CsImageFormat.Png);
        var buffer = ArrayPool<byte>.Shared.Rent(capacity);
        try
        {
            if (!ImageCodec.TryEncodePng(pixels, width, height, stride, options, buffer, out var written, out var error))
            {
                throw new InvalidOperationException($"PNG 编码失败: {error}");
            }

            return (buffer.AsSpan(0, written).ToArray(), "image/png", ".png");
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    private static (byte[] Content, string MediaType, string Extension) EncodeWebpLossy(
        ReadOnlySpan<byte> pixels, int width, int height, int stride, int quality,
        in ImageMetadata metadata)
    {
        var options = new WebpLossyEncodeOptions
        {
            Quality = Math.Clamp(quality, 1, 100),
            Metadata = metadata,
        };
        var capacity = ImageCodec.GetMaxEncodedSize(width, height, CsImageFormat.Webp);
        var buffer = ArrayPool<byte>.Shared.Rent(capacity);
        try
        {
            if (!ImageCodec.TryEncodeWebpLossy(pixels, width, height, stride, options, buffer, out var written, out var error))
            {
                throw new InvalidOperationException($"WebP 编码失败: {error}");
            }

            return (buffer.AsSpan(0, written).ToArray(), "image/webp", ".webp");
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <summary>
    /// 无损 WebP 编码：为无损源（VP8L）保留无损特性。有损重编码会让小体积无损图
    /// 膨胀数倍并丢质量；容量上界沿用通用 GetMaxEncodedSize。
    /// </summary>
    private static (byte[] Content, string MediaType, string Extension) EncodeWebpLossless(
        ReadOnlySpan<byte> pixels, int width, int height, int stride, in ImageMetadata metadata)
    {
        var options = new WebpLosslessEncodeOptions { Metadata = metadata };
        var capacity = ImageCodec.GetMaxEncodedSize(width, height, CsImageFormat.Webp);
        var buffer = ArrayPool<byte>.Shared.Rent(capacity);
        try
        {
            if (!ImageCodec.TryEncodeWebpLossless(
                    pixels, width, height, stride, options, buffer, out var written, out var error))
            {
                throw new InvalidOperationException($"WebP 无损编码失败: {error}");
            }

            return (buffer.AsSpan(0, written).ToArray(), "image/webp", ".webp");
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    private static (byte[] Content, string MediaType, string Extension) EncodeGif(
        ReadOnlySpan<byte> pixels, int width, int height, int stride)
    {
        var capacity = ImageCodec.GetMaxEncodedSize(width, height, CsImageFormat.Gif);
        var buffer = ArrayPool<byte>.Shared.Rent(capacity);
        try
        {
            if (!ImageCodec.TryEncodeGif(pixels, width, height, stride, GifEncodeOptions.Default, buffer, out var written, out var error))
            {
                throw new InvalidOperationException($"GIF 编码失败: {error}");
            }

            return (buffer.AsSpan(0, written).ToArray(), "image/gif", ".gif");
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <summary>
    /// 按输出选项与原始扩展名解析目标格式（避免同一个判断在多处重复）
    /// </summary>
    private static CsImageFormat ResolveOutputFormat(CoreImageFormat format, string extension) =>
        format == CoreImageFormat.Original ? GetFormatFromExtension(extension) : MapOutputFormat(format);

    /// <summary>
    /// Flint 输出格式枚举 → imgcs 格式枚举
    /// </summary>
    private static CsImageFormat MapOutputFormat(CoreImageFormat format) => format switch
    {
        CoreImageFormat.Jpeg => CsImageFormat.Jpeg,
        CoreImageFormat.Png => CsImageFormat.Png,
        CoreImageFormat.WebP or CoreImageFormat.Avif => CsImageFormat.Webp,
        CoreImageFormat.Gif => CsImageFormat.Gif,
        _ => CsImageFormat.Jpeg
    };

    /// <summary>
    /// 根据扩展名获取格式
    /// </summary>
    private static CsImageFormat GetFormatFromExtension(string extension)
    {
        return extension.ToLowerInvariant() switch
        {
            ".jpg" or ".jpeg" => CsImageFormat.Jpeg,
            ".png" => CsImageFormat.Png,
            ".webp" => CsImageFormat.Webp,
            ".gif" => CsImageFormat.Gif,
            ".avif" => CsImageFormat.Webp,
            _ => CsImageFormat.Jpeg
        };
    }

    /// <summary>
    /// 计算内容哈希（SHA256）
    /// </summary>
    private static string ComputeHash(ReadOnlySpan<byte> content)
    {
        Span<byte> hashBytes = stackalloc byte[32];
        SHA256.HashData(content, hashBytes);
        return Convert.ToHexString(hashBytes).ToLowerInvariant();
    }

    /// <summary>
    /// 计算 SRI 哈希
    /// </summary>
    private static string ComputeSriHash(ReadOnlySpan<byte> content)
    {
        Span<byte> hashBytes = stackalloc byte[32];
        SHA256.HashData(content, hashBytes);
        return $"sha256-{Convert.ToBase64String(hashBytes)}";
    }

    /// <summary>
    /// 生成输出路径
    /// </summary>
    private static string GenerateOutputPath(string sourcePath, string newExtension)
    {
        var directory = Path.GetDirectoryName(sourcePath) ?? string.Empty;
        var fileName = Path.GetFileNameWithoutExtension(sourcePath);
        return Path.Combine(directory, fileName + newExtension);
    }

    /// <summary>
    /// 生成带指纹的路径
    /// </summary>
    private static string GenerateFingerprintedPath(string outputPath, string hash)
    {
        var directory = Path.GetDirectoryName(outputPath) ?? string.Empty;
        var fileName = Path.GetFileNameWithoutExtension(outputPath);
        var extension = Path.GetExtension(outputPath);
        // 使用哈希的前 8 位作为指纹
        var fingerprint = hash[..8];
        return Path.Combine(directory, $"{fileName}.{fingerprint}{extension}");
    }

    /// <summary>
    /// 在文件名中插入宽度后缀
    /// </summary>
    private static string InsertWidthSuffix(string path, int width)
    {
        var directory = Path.GetDirectoryName(path) ?? string.Empty;
        var fileName = Path.GetFileNameWithoutExtension(path);
        var extension = Path.GetExtension(path);
        return Path.Combine(directory, $"{fileName}-{width}w{extension}");
    }
}

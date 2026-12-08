// Flint 静态站点生成器
// 图像处理器单元测试

using Flint.Core.Assets;
using Flint.Core.Models;
using Xunit;

// 使用别名解决类型冲突
using CoreResizeMode = Flint.Core.Models.ResizeMode;

namespace Flint.Core.Tests.Assets;

/// <summary>
/// 图像处理器单元测试
/// </summary>
public class ImageProcessorTests
{
    private readonly ImageProcessor _processor;

    public ImageProcessorTests()
    {
        _processor = new ImageProcessor();
    }

    #region 辅助方法

    /// <summary>
    /// 创建测试用的 JPEG 图像
    /// </summary>
    private static AssetFile CreateTestJpegImage(int width, int height, string path = "test.jpg")
    {
        return new AssetFile
        {
            SourcePath = path,
            MediaType = "image/jpeg",
            Content = TestImageFactory.CreateSolidJpeg(width, height),
            ModifiedTime = DateTimeOffset.UtcNow
        };
    }

    /// <summary>
    /// 创建测试用的 PNG 图像
    /// </summary>
    private static AssetFile CreateTestPngImage(int width, int height, string path = "test.png")
    {
        return new AssetFile
        {
            SourcePath = path,
            MediaType = "image/png",
            Content = TestImageFactory.CreateSolidPng(width, height),
            ModifiedTime = DateTimeOffset.UtcNow
        };
    }

    #endregion

    #region GetImageInfo 测试

    [Fact]
    public void GetImageInfo_应该返回正确的图像尺寸()
    {
        // Arrange
        var image = CreateTestJpegImage(800, 600);

        // Act
        var info = _processor.GetImageInfo(image);

        // Assert
        Assert.Equal(800, info.Width);
        Assert.Equal(600, info.Height);
    }

    [Fact]
    public void GetImageInfo_应该返回正确的格式()
    {
        // Arrange
        var jpegImage = CreateTestJpegImage(100, 100);
        var pngImage = CreateTestPngImage(100, 100);

        // Act
        var jpegInfo = _processor.GetImageInfo(jpegImage);
        var pngInfo = _processor.GetImageInfo(pngImage);

        // Assert
        Assert.Equal("JPEG", jpegInfo.Format, StringComparer.OrdinalIgnoreCase);
        Assert.Equal("PNG", pngInfo.Format, StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public void GetImageInfo_应该计算正确的宽高比()
    {
        // Arrange
        var image = CreateTestJpegImage(1920, 1080);

        // Act
        var info = _processor.GetImageInfo(image);

        // Assert
        Assert.Equal(16.0 / 9.0, info.AspectRatio, 2);
    }

    [Fact]
    public void GetImageInfo_PNG不透明图像应该标记无透明通道()
    {
        // Arrange
        var pngImage = CreateTestPngImage(100, 100);

        // Act
        var info = _processor.GetImageInfo(pngImage);

        // Assert：imgcs 的 HasAlpha 按源数据实际通道报告——编码器对全不透明输入
        // 输出 RGB（color type 2），因此这里应为 false（旧 ImageSharp 实现按
        // 「PNG 格式名」恒报 true，属格式猜测而非数据事实）
        Assert.False(info.HasAlpha);
    }

    [Fact]
    public void GetImageInfo_带透明像素的PNG应该标记有透明通道()
    {
        // Arrange：半透明像素使编码器保留 alpha 通道
        var pngImage = new AssetFile
        {
            SourcePath = "alpha.png",
            MediaType = "image/png",
            Content = TestImageFactory.CreateSolidPng(100, 100, a: 128),
            ModifiedTime = DateTimeOffset.UtcNow
        };

        // Act
        var info = _processor.GetImageInfo(pngImage);

        // Assert
        Assert.True(info.HasAlpha);
    }

    #endregion

    #region ProcessAsync 测试

    [Fact]
    public async Task ProcessAsync_不指定尺寸应该保持原始大小()
    {
        // Arrange
        var image = CreateTestJpegImage(800, 600);
        var options = ImageProcessingOptions.Default;

        // Act
        var result = await _processor.ProcessAsync(image, options);

        // Assert
        Assert.NotNull(result);
        Assert.NotEmpty(result.ContentHash);
        Assert.NotEmpty(result.Integrity!);
    }

    [Fact]
    public async Task ProcessAsync_指定宽度应该按比例缩放()
    {
        // Arrange
        var image = CreateTestJpegImage(800, 600);
        var options = new ImageProcessingOptions
        {
            Width = 400,
            ResizeMode = CoreResizeMode.Fit,
            Quality = 85
        };

        // Act
        var result = await _processor.ProcessAsync(image, options);

        // Assert
        // 验证输出图像尺寸
        var (outputWidth, outputHeight) = TestImageFactory.Dimensions(result.Content);
        Assert.Equal(400, outputWidth);
        Assert.Equal(300, outputHeight); // 保持 4:3 比例
    }

    [Fact]
    public async Task ProcessAsync_指定高度应该按比例缩放()
    {
        // Arrange
        var image = CreateTestJpegImage(800, 600);
        var options = new ImageProcessingOptions
        {
            Height = 300,
            ResizeMode = CoreResizeMode.Fit,
            Quality = 85
        };

        // Act
        var result = await _processor.ProcessAsync(image, options);

        // Assert
        var (outputWidth, outputHeight) = TestImageFactory.Dimensions(result.Content);
        Assert.Equal(400, outputWidth);
        Assert.Equal(300, outputHeight);
    }

    [Fact]
    public async Task ProcessAsync_转换为WebP格式()
    {
        // Arrange
        var image = CreateTestJpegImage(400, 300);
        var options = new ImageProcessingOptions
        {
            OutputFormat = ImageFormat.WebP,
            Quality = 80
        };

        // Act
        var result = await _processor.ProcessAsync(image, options);

        // Assert
        Assert.Equal("image/webp", result.MediaType);
        Assert.EndsWith(".webp", result.OutputPath);
    }

    [Fact]
    public async Task ProcessAsync_转换为PNG格式()
    {
        // Arrange
        var image = CreateTestJpegImage(400, 300);
        var options = new ImageProcessingOptions
        {
            OutputFormat = ImageFormat.Png,
            Quality = 85
        };

        // Act
        var result = await _processor.ProcessAsync(image, options);

        // Assert
        Assert.Equal("image/png", result.MediaType);
        Assert.EndsWith(".png", result.OutputPath);
    }

    [Fact]
    public async Task ProcessAsync_应该生成内容哈希()
    {
        // Arrange
        var image = CreateTestJpegImage(200, 200);
        var options = ImageProcessingOptions.Default;

        // Act
        var result = await _processor.ProcessAsync(image, options);

        // Assert
        Assert.NotNull(result.ContentHash);
        Assert.Equal(64, result.ContentHash.Length); // SHA256 = 64 hex chars
    }

    [Fact]
    public async Task ProcessAsync_应该生成SRI哈希()
    {
        // Arrange
        var image = CreateTestJpegImage(200, 200);
        var options = ImageProcessingOptions.Default;

        // Act
        var result = await _processor.ProcessAsync(image, options);

        // Assert
        Assert.NotNull(result.Integrity);
        Assert.StartsWith("sha256-", result.Integrity);
    }

    [Fact]
    public async Task ProcessAsync_应该生成带指纹的路径()
    {
        // Arrange
        var image = CreateTestJpegImage(200, 200, "images/photo.jpg");
        var options = ImageProcessingOptions.Default;

        // Act
        var result = await _processor.ProcessAsync(image, options);

        // Assert
        Assert.NotNull(result.FingerprintedPath);
        Assert.Contains("photo.", result.FingerprintedPath);
    }

    [Fact]
    public async Task ProcessAsync_相同输入应该产生相同哈希()
    {
        // Arrange
        var image = CreateTestJpegImage(200, 200);
        var options = new ImageProcessingOptions
        {
            Width = 100,
            Quality = 85
        };

        // Act
        var result1 = await _processor.ProcessAsync(image, options);
        var result2 = await _processor.ProcessAsync(image, options);

        // Assert
        Assert.Equal(result1.ContentHash, result2.ContentHash);
    }

    [Fact]
    public async Task ProcessAsync_支持取消操作()
    {
        // Arrange
        var image = CreateTestJpegImage(1000, 1000);
        var options = ImageProcessingOptions.Default;
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        // Act & Assert
        // TaskCanceledException 继承自 OperationCanceledException
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => _processor.ProcessAsync(image, options, cts.Token).AsTask());
    }

    #endregion

    #region GenerateResponsiveAsync 测试

    [Fact]
    public async Task GenerateResponsiveAsync_应该生成多个尺寸()
    {
        // Arrange
        var image = CreateTestJpegImage(1920, 1080);
        var widths = new[] { 320, 640, 1280 };

        // Act
        var results = await _processor.GenerateResponsiveAsync(image, widths);

        // Assert
        Assert.Equal(3, results.Count);
    }

    [Fact]
    public async Task GenerateResponsiveAsync_应该过滤大于原始宽度的尺寸()
    {
        // Arrange
        var image = CreateTestJpegImage(500, 400);
        var widths = new[] { 320, 640, 1280, 1920 };

        // Act
        var results = await _processor.GenerateResponsiveAsync(image, widths);

        // Assert
        Assert.Single(results); // 只有 320 小于 500
    }

    [Fact]
    public async Task GenerateResponsiveAsync_空宽度数组应该使用默认值()
    {
        // Arrange
        var image = CreateTestJpegImage(2000, 1500);
        var widths = Array.Empty<int>();

        // Act
        var results = await _processor.GenerateResponsiveAsync(image, widths);

        // Assert
        Assert.True(results.Count > 0);
    }

    [Fact]
    public async Task GenerateResponsiveAsync_输出路径应该包含宽度后缀()
    {
        // Arrange
        var image = CreateTestJpegImage(1000, 800, "photo.jpg");
        var widths = new[] { 400 };

        // Act
        var results = await _processor.GenerateResponsiveAsync(image, widths);

        // Assert
        Assert.Single(results);
        Assert.Contains("-400w", results[0].OutputPath);
    }

    #endregion

    #region 缩放模式测试

    [Fact]
    public async Task ProcessAsync_Fit模式应该保持宽高比()
    {
        // Arrange
        var image = CreateTestJpegImage(800, 600);
        var options = new ImageProcessingOptions
        {
            Width = 400,
            Height = 400,
            ResizeMode = CoreResizeMode.Fit,
            Quality = 85
        };

        // Act
        var result = await _processor.ProcessAsync(image, options);

        // Assert
        var (outputWidth, outputHeight) = TestImageFactory.Dimensions(result.Content);
        // Fit 模式下，图像应该完全在目标尺寸内
        Assert.True(outputWidth <= 400);
        Assert.True(outputHeight <= 400);
    }

    [Fact]
    public async Task ProcessAsync_Stretch模式应该拉伸到目标尺寸()
    {
        // Arrange
        var image = CreateTestJpegImage(800, 600);
        var options = new ImageProcessingOptions
        {
            Width = 400,
            Height = 400,
            ResizeMode = CoreResizeMode.Stretch,
            Quality = 85
        };

        // Act
        var result = await _processor.ProcessAsync(image, options);

        // Assert
        var (outputWidth, outputHeight) = TestImageFactory.Dimensions(result.Content);
        Assert.Equal(400, outputWidth);
        Assert.Equal(400, outputHeight);
    }

    #endregion

    #region 动画 GIF（imgcs 逐帧路径）

    [Fact]
    public async Task ProcessAsync_动画GIF应该保留全部帧并缩放()
    {
        // Arrange：2 帧 40×30 动画 GIF（imgcs ADR-030 编码）
        ImgCs.AnimationFrame[] frames =
        [
            new(TestImageFactory.SolidRgba(40, 30, 255, 0, 0), 100, 0, 0, 40, 30),
            new(TestImageFactory.SolidRgba(40, 30, 0, 0, 255), 100, 0, 0, 40, 30),
        ];
        var capacity = ImgCs.ImageCodec.GetMaxEncodedSizeGifFrames(40, 30, frames.Length);
        var buffer = new byte[capacity];
        Assert.True(ImgCs.ImageCodec.TryEncodeGifFrames(
            frames, 40, 30, ImgCs.GifAnimationEncodeOptions.Default,
            buffer, out var written, out var encodeError), $"测试动画 GIF 编码失败: {encodeError}");

        var asset = new AssetFile
        {
            SourcePath = "images/anim.gif",
            MediaType = "image/gif",
            Content = buffer.AsMemory(0, written),
            ModifiedTime = DateTimeOffset.UtcNow
        };

        // Act：缩到 20 宽（等比 20×15）
        var result = await _processor.ProcessAsync(asset, new ImageProcessingOptions { Width = 20 });

        // Assert：动画帧数与画布尺寸都由产物本身验证（不是只看媒体类型）
        Assert.Equal("image/gif", result.MediaType);
        var decoded = new List<ImgCs.AnimationFrame>();
        Assert.True(ImgCs.ImageCodec.TryEnumerateFrames(
            result.Content.Span, decoded, out var canvas, out var decodeError), $"产物帧枚举失败: {decodeError}");
        Assert.Equal(2, decoded.Count);
        Assert.Equal(20, canvas.Width);
        Assert.Equal(15, canvas.Height);
    }

    #endregion

    #region 边界情况测试

    [Fact]
    public async Task ProcessAsync_非常小的图像应该正常处理()
    {
        // Arrange
        var image = CreateTestJpegImage(10, 10);
        var options = new ImageProcessingOptions
        {
            Width = 5,
            Quality = 85
        };

        // Act
        var result = await _processor.ProcessAsync(image, options);

        // Assert
        Assert.NotNull(result);
        Assert.True(result.Content.Length > 0);
    }

    [Fact]
    public async Task ProcessAsync_质量参数应该影响输出大小()
    {
        // Arrange
        var image = CreateTestJpegImage(500, 500);
        var highQualityOptions = new ImageProcessingOptions
        {
            OutputFormat = ImageFormat.Jpeg,
            Quality = 95
        };
        var lowQualityOptions = new ImageProcessingOptions
        {
            OutputFormat = ImageFormat.Jpeg,
            Quality = 30
        };

        // Act
        var highQualityResult = await _processor.ProcessAsync(image, highQualityOptions);
        var lowQualityResult = await _processor.ProcessAsync(image, lowQualityOptions);

        // Assert
        Assert.True(highQualityResult.Content.Length > lowQualityResult.Content.Length);
    }

    #endregion

    #region 解码格式白名单（安全缓解）

    // imgcs 支持 13 种格式，其中 TIFF/QOI/TGA/PBM/ICO 等是 Flint 从不使用的
    // 解码器。白名单把不可达格式排除在攻击面之外（与 ImageSharp 时代的
    // 6 条公告缓解同口径）。这两条用例锁定白名单本身：TIFF 必须被拒，
    // 且拒绝是显式异常而非静默降级。

    [Fact]
    public async Task ProcessAsync_TIFF图像应该被白名单拒绝()
    {
        // Arrange：用 imgcs 自身编码出合法 TIFF（确保不是靠坏字节偶然触发）
        var tiffBytes = TestImageFactory.CreateSolidTiff(10, 10);

        // 前置确认：这份字节确实是 TIFF，否则本用例会退化成"坏字节"测试
        Assert.Equal(ImgCs.ImageFormat.Tiff, ImgCs.ImageCodec.DetectFormat(tiffBytes));

        var asset = new AssetFile
        {
            SourcePath = "test.tiff",
            MediaType = "image/tiff",
            Content = tiffBytes,
            ModifiedTime = DateTimeOffset.UtcNow
        };

        // Act & Assert
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            async () => await _processor.ProcessAsync(asset, new ImageProcessingOptions()).ConfigureAwait(false));
        Assert.Contains("不支持的图像格式", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ProcessAsync_白名单内的BMP应该正常处理()
    {
        // Arrange：BMP 在白名单内（AssetFile 未把它列为 Image，但解码路径允许），
        // 用于证明白名单不是"只放行 png/jpeg"的过度收紧
        var bmpBytes = TestImageFactory.CreateSolidBmp(20, 20);

        var asset = new AssetFile
        {
            SourcePath = "test.bmp",
            MediaType = "image/bmp",
            Content = bmpBytes,
            ModifiedTime = DateTimeOffset.UtcNow
        };

        // Act
        var result = await _processor.ProcessAsync(asset, new ImageProcessingOptions { Quality = 85 });

        // Assert
        Assert.NotNull(result);
        Assert.True(result.Content.Length > 0);
    }

    #endregion

    #region 换库回归锁定（2026-12-07）

    [Fact]
    public async Task ProcessAsync_EXIF方向应该转正()
    {
        // 源 20x10 + EXIF Orientation=6（顺时针 90°）：旧实现保留 EXIF 由浏览器旋转，
        // 新实现解码时转正（编码不回写 EXIF），产物尺寸应为转正后的 10x20
        var asset = new AssetFile
        {
            SourcePath = "exif6.jpg",
            MediaType = "image/jpeg",
            Content = TestImageFactory.ExifOrientation6Jpeg,
            ModifiedTime = DateTimeOffset.UtcNow
        };

        var result = await _processor.ProcessAsync(asset, ImageProcessingOptions.Default);

        var (width, height) = TestImageFactory.Dimensions(result.Content);
        Assert.Equal(10, width);
        Assert.Equal(20, height);
    }

    [Fact]
    public async Task ProcessAsync_CMYK颜色空间的JPEG应该正常解码()
    {
        // imgcs 0.2.0 起支持 CMYK/YCCK（ADR-033）。PIL 样本 CMYK (0,128,128,0)
        // 按 Adobe 约定转换为 sRGB 后约为 (255,127,127)
        var asset = new AssetFile
        {
            SourcePath = "cmyk.jpg",
            MediaType = "image/jpeg",
            Content = TestImageFactory.CmykJpeg,
            ModifiedTime = DateTimeOffset.UtcNow
        };

        var result = await _processor.ProcessAsync(asset, ImageProcessingOptions.Default);

        var (width, height) = TestImageFactory.Dimensions(result.Content);
        Assert.Equal(16, width);
        Assert.Equal(16, height);
        var (r, g, b, _) = TestImageFactory.PixelAt(result.Content, 0, 0);
        Assert.InRange(r, 250, 255);
        Assert.InRange(g, 120, 135);
        Assert.InRange(b, 120, 135);
    }

    [Fact]
    public async Task ProcessAsync_APNG有变换应该保留帧()
    {
        // imgcs 0.2.0 起提供 APNG 帧编码，有尺寸变换时不再退化为首帧
        var asset = new AssetFile
        {
            SourcePath = "anim.png",
            MediaType = "image/png",
            Content = TestImageFactory.AnimatedPng,
            ModifiedTime = DateTimeOffset.UtcNow
        };

        var result = await _processor.ProcessAsync(asset, new ImageProcessingOptions { Width = 10 });

        var frames = new List<ImgCs.AnimationFrame>();
        Assert.True(ImgCs.ImageCodec.TryEnumerateFrames(result.Content.Span, frames, out var canvas, out _));
        Assert.Equal(2, frames.Count);
        Assert.Equal(10, canvas.Width);
        Assert.Equal(5, canvas.Height);
    }

    [Fact]
    public async Task ProcessAsync_无损WebP源_输出保持无损()
    {
        // 无损 VP8L 源若按有损重编码，会丢质量并把小体积图放大数倍（0.2.0 时代的
        // 644 B → 2872 B）。0.3.0 的 IsLossless + TryEncodeWebpLossless 让重编码保持无损。
        var rgba = TestImageFactory.SolidRgba(40, 30, 10, 200, 10);
        var capacity = ImgCs.ImageCodec.GetMaxEncodedSize(40, 30, ImgCs.ImageFormat.Webp);
        var buffer = new byte[capacity];
        Assert.True(ImgCs.ImageCodec.TryEncodeWebpLossless(
            rgba, 40, 30, 40 * 4, ImgCs.WebpLosslessEncodeOptions.Default,
            buffer, out var written, out var encodeError), $"无损 WebP 夹具编码失败: {encodeError}");
        var source = buffer.AsSpan(0, written).ToArray();

        // 夹具自检：源确实是无损 WebP
        Assert.True(ImgCs.ImageCodec.TryReadInfo(source, out var sourceInfo, out _));
        Assert.True(sourceInfo.IsLossless);

        var result = await _processor.ProcessAsync(
            new AssetFile
            {
                SourcePath = "lossless.webp",
                MediaType = "image/webp",
                Content = source,
                ModifiedTime = DateTimeOffset.UtcNow
            },
            ImageProcessingOptions.Default);

        Assert.True(ImgCs.ImageCodec.TryReadInfo(result.Content.Span, out var outputInfo, out _));
        Assert.True(outputInfo.IsLossless, "无损源重编码后应保持无损");
        Assert.True(
            result.Content.Length < source.Length * 2,
            $"无损重编码不应膨胀（源 {source.Length} B，产物 {result.Content.Length} B）");
    }

    [Fact]
    public async Task ProcessAsync_动画WebP有变换应该保留帧()
    {
        // imgcs 0.2.0 起提供动画 WebP 帧编码；产物为有损，只断言帧数与画布
        var asset = new AssetFile
        {
            SourcePath = "anim.webp",
            MediaType = "image/webp",
            Content = TestImageFactory.AnimatedWebp,
            ModifiedTime = DateTimeOffset.UtcNow
        };

        var result = await _processor.ProcessAsync(asset, new ImageProcessingOptions { Width = 10 });

        var frames = new List<ImgCs.AnimationFrame>();
        Assert.True(ImgCs.ImageCodec.TryEnumerateFrames(result.Content.Span, frames, out var canvas, out _));
        Assert.Equal(2, frames.Count);
        Assert.Equal(10, canvas.Width);
        Assert.Equal(5, canvas.Height);
    }

    [Fact]
    public async Task ProcessAsync_多帧GIF无变换应该直通并保留帧与循环()
    {
        var gif = CreateLoopingGif(frameCount: 3, loopCount: 2);
        var asset = new AssetFile
        {
            SourcePath = "anim.gif",
            MediaType = "image/gif",
            Content = gif,
            ModifiedTime = DateTimeOffset.UtcNow
        };

        var result = await _processor.ProcessAsync(asset, ImageProcessingOptions.Default);

        Assert.Equal(gif, result.Content.ToArray());
        var frames = new List<ImgCs.AnimationFrame>();
        Assert.True(ImgCs.ImageCodec.TryEnumerateFrames(result.Content.Span, frames, out _, out _));
        Assert.Equal(3, frames.Count);
        Assert.Equal(2, TestImageFactory.ReadGifLoopCount(result.Content.Span));
    }

    [Fact]
    public async Task ProcessAsync_多帧GIF有变换应该保留帧与循环()
    {
        var gif = CreateLoopingGif(frameCount: 3, loopCount: 2);
        var asset = new AssetFile
        {
            SourcePath = "anim.gif",
            MediaType = "image/gif",
            Content = gif,
            ModifiedTime = DateTimeOffset.UtcNow
        };

        var result = await _processor.ProcessAsync(asset, new ImageProcessingOptions { Width = 10 });

        var frames = new List<ImgCs.AnimationFrame>();
        Assert.True(ImgCs.ImageCodec.TryEnumerateFrames(result.Content.Span, frames, out var canvas, out _));
        Assert.Equal(3, frames.Count);
        Assert.Equal(10, canvas.Width);
        Assert.Equal(5, canvas.Height);
        Assert.Equal(2, TestImageFactory.ReadGifLoopCount(result.Content.Span));
    }

    [Fact]
    public async Task ProcessAsync_APNG无变换应该直通并保留帧()
    {
        // imgcs 没有 APNG 编码器：无变换时直通原字节，避免动画退化为首帧
        var asset = new AssetFile
        {
            SourcePath = "anim.png",
            MediaType = "image/png",
            Content = TestImageFactory.AnimatedPng,
            ModifiedTime = DateTimeOffset.UtcNow
        };

        var result = await _processor.ProcessAsync(asset, ImageProcessingOptions.Default);

        Assert.Equal(TestImageFactory.AnimatedPng, result.Content.ToArray());
        var frames = new List<ImgCs.AnimationFrame>();
        Assert.True(ImgCs.ImageCodec.TryEnumerateFrames(result.Content.Span, frames, out _, out _));
        Assert.Equal(2, frames.Count);
    }

    [Fact]
    public async Task ProcessAsync_动画WebP无变换应该直通并保留帧()
    {
        // 动画 WebP（ANMF）连 TryReadInfo 都不支持，直通是保留动画的唯一无损路径
        var asset = new AssetFile
        {
            SourcePath = "anim.webp",
            MediaType = "image/webp",
            Content = TestImageFactory.AnimatedWebp,
            ModifiedTime = DateTimeOffset.UtcNow
        };

        var result = await _processor.ProcessAsync(asset, ImageProcessingOptions.Default);

        Assert.Equal(TestImageFactory.AnimatedWebp, result.Content.ToArray());
        var frames = new List<ImgCs.AnimationFrame>();
        Assert.True(ImgCs.ImageCodec.TryEnumerateFrames(result.Content.Span, frames, out _, out _));
        Assert.Equal(2, frames.Count);
    }

    [Fact]
    public async Task ProcessAsync_Pad模式应该产生透明边()
    {
        // 100x60 源 Pad 到 100x100：上下各 20 行透明（旧实现因保留 RGB24 像素格式丢 alpha）
        var asset = new AssetFile
        {
            SourcePath = "quads.png",
            MediaType = "image/png",
            Content = TestImageFactory.Quadrants100x60Png,
            ModifiedTime = DateTimeOffset.UtcNow
        };

        var result = await _processor.ProcessAsync(asset, new ImageProcessingOptions
        {
            Width = 100,
            Height = 100,
            ResizeMode = CoreResizeMode.Pad
        });

        var pixels = TestImageFactory.Decode(result.Content, out var width, out var height);
        Assert.Equal(100, width);
        Assert.Equal(100, height);
        Assert.Equal(0, pixels[3]);
        var center = ((50 * 100) + 50) * 4;
        Assert.Equal(255, pixels[center]);
        Assert.Equal(255, pixels[center + 1]);
        Assert.Equal(0, pixels[center + 2]);
    }

    private static byte[] CreateLoopingGif(int frameCount, int loopCount)
    {
        var frames = new ImgCs.AnimationFrame[frameCount];
        for (var i = 0; i < frameCount; i++)
        {
            var color = (byte)(i * 80);
            frames[i] = new ImgCs.AnimationFrame(
                TestImageFactory.SolidRgba(20, 10, color, 0, (byte)(255 - color)),
                50, 0, 0, 20, 10);
        }

        var capacity = ImgCs.ImageCodec.GetMaxEncodedSizeGifFrames(20, 10, frameCount);
        var buffer = new byte[capacity];
        Assert.True(ImgCs.ImageCodec.TryEncodeGifFrames(
            frames, 20, 10, new ImgCs.GifAnimationEncodeOptions { LoopCount = loopCount },
            buffer, out var written, out var error), $"测试 GIF 编码失败: {error}");
        return buffer.AsSpan(0, written).ToArray();
    }

    #endregion
}

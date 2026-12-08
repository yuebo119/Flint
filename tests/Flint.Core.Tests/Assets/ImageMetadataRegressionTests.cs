// Flint 静态站点生成器
// ImgCs 迁移的元数据回归锁定：
// - PNG/WebP 的 EXIF 方向不在 imgcs 的 ApplyOrientation 能力位内，由 Flint 补像素级转正
// - ICC 编码器不回写，由 Flint 在编码后注入（JPEG APP2 / PNG iCCP），仅限 RGB profile
//
// 断言以像素值与 imgcs 的元数据解析为准，不依赖生产辅助类的结果自证：
// 输入端先用 imgcs 确认夹具的方向/profile 被正确识别，再处理并断言输出。

using Flint.Core.Assets;
using Flint.Core.Models;
using Flint.Core.Templates;
using ImgCs;
using Xunit;

namespace Flint.Core.Tests.Assets;

/// <summary>
/// 图像元数据回归测试（EXIF 方向与 ICC profile）。
/// </summary>
public class ImageMetadataRegressionTests
{
    private readonly ImageProcessor _processor = new();

    private static readonly (byte R, byte G, byte B)[] Palette =
    [
        (255, 0, 0),     // A
        (0, 255, 0),     // B
        (0, 0, 255),     // C
        (255, 255, 0),   // D
        (0, 255, 255),   // E
        (255, 0, 255),   // F
    ];

    private static AssetFile Asset(byte[] content, string name, string mediaType) => new()
    {
        SourcePath = name,
        MediaType = mediaType,
        Content = content,
        ModifiedTime = DateTimeOffset.UtcNow,
    };

    /// <summary>EXIF 方向 2..8 的期望像素布局（A..F 对应 <see cref="Palette"/>）</summary>
    private static char[][] ExpectedLayout(int orientation) => orientation switch
    {
        2 => [['C', 'B', 'A'], ['F', 'E', 'D']],
        3 => [['F', 'E', 'D'], ['C', 'B', 'A']],
        4 => [['D', 'E', 'F'], ['A', 'B', 'C']],
        5 => [['A', 'D'], ['B', 'E'], ['C', 'F']],
        6 => [['D', 'A'], ['E', 'B'], ['F', 'C']],
        7 => [['F', 'C'], ['E', 'B'], ['D', 'A']],
        _ => [['C', 'F'], ['B', 'E'], ['A', 'D']],
    };

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    public async Task ProcessAsync_PNG带EXIF方向_像素按EXIF语义转正(int orientation)
    {
        var png = TestImageFactory.WithPngOrientation(TestImageFactory.UniqueColors3x2Png(), orientation);

        // 夹具自检：imgcs 必须把方向读成期望值，否则测试没有验证对象
        Assert.True(ImageCodec.TryReadMetadata(png, out var inputMetadata, out var metadataError));
        Assert.Equal(DecodeError.None, metadataError);
        Assert.Equal(orientation, inputMetadata.Orientation);

        var result = await _processor.ProcessAsync(
            Asset(png, "oriented.png", "image/png"), ImageProcessingOptions.Default);

        var pixels = TestImageFactory.Decode(result.Content, out var width, out var height);
        var expected = ExpectedLayout(orientation);
        Assert.Equal(expected[0].Length, width);
        Assert.Equal(expected.Length, height);

        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var color = Palette[expected[y][x] - 'A'];
                var i = ((y * width) + x) * 4;
                Assert.Equal(color.R, pixels[i]);
                Assert.Equal(color.G, pixels[i + 1]);
                Assert.Equal(color.B, pixels[i + 2]);
            }
        }

        // 产物不再携带 EXIF：方向已固化进像素，再叠加 EXIF 会二次旋转
        Assert.True(ImageCodec.TryReadMetadata(result.Content, out var outputMetadata, out _));
        Assert.Equal(1, outputMetadata.Orientation);
    }

    [Theory]
    [InlineData("image/jpeg", ".jpg")]
    [InlineData("image/png", ".png")]
    public async Task ProcessAsync_源带RGB_ICC_输出保留profile(string mediaType, string extension)
    {
        var icc = TestImageFactory.FakeIcc("RGB ");
        var source = extension == ".jpg"
            ? TestImageFactory.WithJpegIcc(TestImageFactory.CreateSolidJpeg(20, 10), icc)
            : TestImageFactory.WithPngIcc(TestImageFactory.CreateSolidPng(20, 10), icc);

        Assert.True(ImageCodec.TryReadMetadata(source, out var inputMetadata, out _));
        Assert.True(inputMetadata.IccProfile.Span.SequenceEqual(icc));

        var result = await _processor.ProcessAsync(
            Asset(source, "icc" + extension, mediaType), ImageProcessingOptions.Default);

        Assert.True(ImageCodec.TryReadMetadata(result.Content, out var outputMetadata, out _));
        Assert.True(outputMetadata.HasIccProfile, "重编码后应保留 ICC profile");
        Assert.True(
            outputMetadata.IccProfile.Span.SequenceEqual(icc),
            "输出 ICC 应与源 profile 逐字节一致");
    }

    [Theory]
    [InlineData("image/jpeg", ".jpg")]
    [InlineData("image/png", ".png")]
    public async Task ProcessAsync_源带CMYK_ICC_不回写profile(string mediaType, string extension)
    {
        // CMYK profile 与解码得到的 RGB 像素不匹配：回写会让浏览器按 CMYK 解释 RGB 数据
        var icc = TestImageFactory.FakeIcc("CMYK");
        var source = extension == ".jpg"
            ? TestImageFactory.WithJpegIcc(TestImageFactory.CreateSolidJpeg(20, 10), icc)
            : TestImageFactory.WithPngIcc(TestImageFactory.CreateSolidPng(20, 10), icc);

        var result = await _processor.ProcessAsync(
            Asset(source, "cmyk-icc" + extension, mediaType), ImageProcessingOptions.Default);

        Assert.True(ImageCodec.TryReadMetadata(result.Content, out var outputMetadata, out _));
        Assert.False(outputMetadata.HasIccProfile, "CMYK profile 不应回写到 RGB 产物");
    }

    [Fact]
    public void TransformImage_PNG带方向_按显示尺寸规划几何()
    {
        // 源 3x2 + 方向 6 → 显示坐标 2x3；resize "2x" 后应为 2x3（不按源宽 3 计算）
        var png = TestImageFactory.WithPngOrientation(TestImageFactory.UniqueColors3x2Png(), 6);
        var resource = new TemplateResource
        {
            Name = "img/oriented.png",
            ResourceType = "image",
            MediaType = "image/png",
            BinaryContent = png,
        };

        var result = TemplateAssetTransforms.TransformImage(
            resource, "resize", "2x", "https://example.com/", null);

        Assert.NotNull(result);
        Assert.Equal(2, result!.Width);
        Assert.Equal(3, result.Height);
        var (width, height) = TestImageFactory.Dimensions(result.BinaryContent!.Value);
        Assert.Equal(2, width);
        Assert.Equal(3, height);
    }

    [Fact]
    public void ProbeImageSize_PNG带方向_返回显示宽高()
    {
        var png = TestImageFactory.WithPngOrientation(TestImageFactory.UniqueColors3x2Png(), 6);
        var resource = new TemplateResource
        {
            Name = "img/oriented.png",
            ResourceType = "image",
            MediaType = "image/png",
            BinaryContent = png,
        };

        var size = TemplateAssetTransforms.ProbeImageSize(resource, null);

        Assert.NotNull(size);
        Assert.Equal(2, size!.Value.Width);
        Assert.Equal(3, size.Value.Height);
    }
}

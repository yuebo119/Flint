# ImgCs 需求跟踪（Flint 侧）

> 需求本体（24 条库侧需求、验收判据、语料清单与生成要点）在 ImgCs 仓库：
> `docs/image-capability-requirements-2026-12-08.md`，提交 `c3b7659`（纯需求版，无实现细节与外部做法）。
> 本文档只保留 Flint 侧待办与对拍证据，避免两份需求正文分叉。
> 日期：2026-12-08

## 对拍证据摘要

30 张语料，Flint 迁移前实现（ImageSharp 3.1.12，提交 9638276）与新实现（ImgCs 0.2.0）同输入对比。只列有差异或需要跟踪的项。

| 场景 | 迁移前 | 当前实现 | 判定 |
| --- | --- | --- | --- |
| PNG 带 EXIF 方向 6 | 400×300，保留 EXIF，浏览器旋转 | 修复前 400×300 未转正且无 EXIF，修复后 300×400 已转正 | 已修（本地 `ImageMetadataSupport`） |
| WebP 带 EXIF 方向 6 | 保留 EXIF | 修复前未转正，修复后 300×400 | 已修 |
| JPEG 带 EXIF 方向 6 | 保留 EXIF | 转正为 300×400，无 EXIF | 等价 |
| JPEG/PNG 带 RGB ICC | 588 字节 | 修复前 0，修复后 588 字节逐字节一致 | 已修 |
| JPEG 带 CMYK ICC | 588 字节 | 不写入（正确） | 有意过滤 |
| 16 位灰度 PNG | 16 位输出 | 1-bit 调色板，242 B | 能力边界，登记 |
| 截断 JPEG | 400×300，4907 B | 拒绝，管线降级直通原图 | 能力边界，登记 |
| 灰度 JPEG | 灰度，4577 B | 彩色 4:4:4，6769 B（+48%） | 能力边界，登记 |
| 动画 GIF/APNG/WebP | 重编码保帧 | 无变换直通，有变换逐帧重建，帧数与循环一致 | 等价或更好 |
| 透明 GIF/PNG/WebP | 保留 alpha | 逐像素 alpha 差 0 | 一致 |
| 静态 WebP 无损源 | 有损重编码 | 有损重编码，644 B 变 2872 B | Flint 侧待修（需库提供 IsLossless） |

## Flint 侧待办

这六条 ImgCs 现有 API 都能覆盖，不属于库需求。

| 编号 | 问题 | 证据 | 修法 |
| --- | --- | --- | --- |
| F1 | 静态 PNG/WebP 每图多一次完整解码 | `ProcessAsync` 直接调用 `TryEnumerateFrames`，静态图走 `EnumerateSingleFrame` 内部 `TryDecode` 一次 | 先 `TryReadAnimationInfo` 判 `FrameCount > 1`，静态图直接走解码路径 |
| F2 | 动画帧全量驻留 | `TryEnumerateFrames` 支持 `ICollection` 流式消费，当前传 `List` 全存 | 传只保留当前帧的集合，或用 `FrameCount` 先设上限 |
| F3 | WebP 动画尺寸兜底路径过时 | 0.2.0 的 `TryReadInfo` 对动画 WebP 已返回 400×300（实测 `anim.webp`） | 删除全帧枚举兜底，直接用 `TryReadInfo`，同步修正注释 |
| F4 | 无损 WebP 被有损重编码 | 644 B 源变 2872 B（+346%），`EncodeStatic` 的 WebP 分支永远走 lossy | 依赖库侧 IsLossless，源无损时直通或无损编码 |
| F5 | 未使用 JPEG DCT 缩放 | `DecodeOptions.ScaleDenom` 支持 1/2、1/4、1/8 | 缩略图路径按目标尺寸选分母，再 Lanczos 收尾；收益需实测 |
| F6 | 过时注释与口径残留 | `ProbeImageSize` 的 WebP 兜底注释 | 复查注释与白名单口径 |

F1 与 F3 是纯收益，不依赖库版本，可立即做。F5 的收益取决于熵解码与 IDCT 的占比，DCT 缩放不减少熵解码，建议先实测 2、4、8 三档。

## 库需求落地后可删除的 Flint 代码

| 位置 | 规模 | 条件 |
| --- | --- | --- |
| `src/Flint.Core/Assets/ImageMetadataSupport.cs` | 284 行 | 库侧方向与元数据编码落地（IR-01、IR-02） |
| `tests/Flint.Core.Tests/Assets/ImageMetadataRegressionTests.cs` | 179 行 | 迁为库内验收用例 |
| `tests/Flint.Core.Tests/TestImageFactory.cs` 的元数据夹具 | 约 150 行 | 随上两项删除 |

## 已登记的行为边界

- 16 位 PNG 降 8 位
- 截断 JPEG 严格拒绝（默认降级直通原图）
- 灰度 JPEG 体积 +48%
- WebP 的 ICC 不保留
- 动画无变换时直通原字节，体积可能大于重新编码

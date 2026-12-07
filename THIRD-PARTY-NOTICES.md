# 第三方组件许可声明

本文件登记 Flint 运行时依赖的第三方组件及其许可，供下游使用者与再分发者核对。
Flint 本体以 MIT 许可发布（见 `LICENSE`）。本文档对应 0.4.0 线（ImgCs 迁移后，2026-12-07）。

## 运行时直接依赖

| 组件 | 版本 | 许可 | 说明 |
| --- | --- | --- | --- |
| System.CommandLine | 3.0.0 | MIT | CLI 解析 |
| Scriban | 7.6.1 | BSD-2-Clause | Hugo 兼容模板引擎 |
| Fluid.Core | 3.0.0 | MIT | Liquid 主力模板引擎 |
| Markdig | 1.6.0 | BSD-2-Clause | Markdown 解析 |
| ImgCs | 0.1.0 | MIT | 图片编解码（格式识别/解码/编码） |
| ImgCs.Imaging | 0.1.0 | MIT | 图片重采样、几何变换与滤镜 |
| Tommy | 3.1.2 | MIT | TOML 解析 |
| VYaml | 1.6.1 | MIT | YAML 解析 |
| System.Diagnostics.PerformanceCounter | 11.0.0 | MIT | DevTools 性能采样（仅开发工具） |

## 传递依赖

| 组件 | 版本 | 许可 | 来源 |
| --- | --- | --- | --- |
| Parlot | 2.3.1 | BSD-3-Clause | Fluid 的解析器 |
| VYaml.Annotations | 1.6.1 | MIT | VYaml |

## 图像库迁移记录（2026-12-07）

Flint 0.4.0 及之前使用 SixLabors.ImageSharp 3.1.12，原因是 ImageSharp 自 3.2.0 起
在 Release 构建强制校验商业许可 key，而 3.1.12 带 6 条已公告漏洞
（4 High + 2 Moderate，集中在 TIFF 解码/编码、ICC CLUT、HistogramEqualization），
构成「升级被许可阻断、留旧版带漏洞」的死结。当时的缓解是解码格式白名单
（PNG/JPEG/GIF/WebP/BMP）把 TIFF 等不可达解码器排除在攻击面之外。

2026-12-07 迁移到 ImgCs 0.1.0（MIT，纯托管，NativeAOT 兼容，零第三方运行时依赖），
同时：

- 移除 `SixLabors.ImageSharp` 包引用与 `Directory.Build.props` 中为该版本登记的
  6 条 `NuGetAuditSuppress`（压制条目随包引用一起删除，不再全局压制任何公告）
- 移除 `LICENSES/Apache-2.0.txt`（此前仅为满足 ImageSharp 的 Apache 2.0 再分发
  声明而收录；其余运行时不依赖 Apache-2.0 许可的组件）
- 保留解码白名单（13 种格式 → 5 种允许格式），TIFF/QOI/TGA/PBM/ICO 等解码器
  仍不可达

已知行为差异（迁移时登记）：

- 缩放与编码产物字节全部变化（重采样内核从浮点 Lanczos3 换为 Q16 定点两趟实现），
  站点指纹 URL 与 `--cache` 缓存首轮全量失效
- 图像编码不再回写 EXIF/ICC 元数据。EXIF Orientation 改为解码时转正（`DecoderOptions
  ApplyOrientation`），产物没有 EXIF 但浏览器显示方向与原图一致；ICC 色彩配置丢失，
  非 sRGB 源（Adobe RGB/P3）重编码后按 sRGB 解释
- JPEG 编码固定 4:4:4 色度（旧实现 ImageSharp 默认 4:2:0）。色度质量提升（PNG 源
  转 JPEG 的纯色/高对比图 PSNR 从 16-37 dB 提升到 50-53 dB），照片体积约 +5%
  （3840×2160 样本 740 KB 对 705 KB），照片 PSNR 与旧基线持平（46.2 对 46.4 dB）
- WebP 有损编码质量低于 ImageSharp 基线（照片样本 PSNR 41.2 对 43.4 dB，体积约
  -40%；高频图案体积反而更大），ImgCs ADR-026 已登记该差距并按发布裁决公开
- GIF 动画：无尺寸变换时直通原字节（保留帧、延迟与循环次数）；有变换时逐帧重建
  （每帧整画布，体积大于帧差编码），循环次数从源 GIF 的 NETSCAPE2.0 扩展保留
- APNG 与动画 WebP：无尺寸变换且输出原格式时直通原字节保留动画（imgcs 没有这两类
  编码器）；有变换或转格式时取首帧
- CMYK/YCCK 与算术编码/12 位 JPEG 不受支持（旧 ImageSharp 可解 CMYK）。资产管线
  在 `FailOnProcessingError=false` 时回退直通原图；模板 `images` 变换会抛出带
  「先转换为 sRGB JPEG」提示的错误
- BMP 直通；16 位 PNG 解码后按 8 位输出（网页展示无差异）
- Pad 模式：旧实现因保留 RGB24 像素格式丢失 alpha（角落为黑色不透明），新实现输出
  透明填充（调色板 + tRNS）

## 外部二进制依赖（不随 Flint 分发）

以下工具由使用者自行安装，Flint 只负责调用：

| 工具 | 用途 | 许可 |
| --- | --- | --- |
| Dart Sass（sass CLI） | SCSS 编译 | MIT |
| Lightning CSS | CSS 压缩 | MPL-2.0 |
| esbuild | JS 打包压缩 | MIT |
| git | 模块管理与部署 | GPL-2.0 |

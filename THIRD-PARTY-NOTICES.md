# 第三方组件许可声明

本文件登记 Flint 运行时依赖的第三方组件及其许可，供下游使用者与再分发者核对。
Flint 本体以 MIT 许可发布（见 `LICENSE`）。本文档对应 0.4.2 线（ImgCs 迁移后，2026-12-16）。

## 运行时直接依赖

| 组件 | 版本 | 许可 | 说明 |
| --- | --- | --- | --- |
| System.CommandLine | 3.0.1 | MIT | CLI 解析 |
| Scriban | 7.6.1 | BSD-2-Clause | Hugo 兼容模板引擎 |
| Fluid.Core | 3.0.1 | MIT | Liquid 主力模板引擎 |
| Markdig | 1.6.0 | BSD-2-Clause | Markdown 解析 |
| ImgCs | 0.4.0 | MIT | 图片编解码（格式识别/解码/编码/元数据） |
| ImgCs.Abstractions | 0.4.0 | MIT | 图片处理的公共抽象层 |
| ImgCs.Imaging | 0.4.0 | MIT | 图片重采样、几何变换与滤镜 |
| Tommy | 3.1.2 | MIT | TOML 解析 |
| VYaml | 1.6.2 | MIT | YAML 解析 |
| System.Diagnostics.PerformanceCounter | 11.0.1 | MIT | DevTools 性能采样（仅开发工具） |

## 传递依赖

| 组件 | 版本 | 许可 | 来源 |
| --- | --- | --- | --- |
| Parlot | 2.5.1 | BSD-3-Clause | Fluid 的解析器 |
| VYaml.Annotations | 1.6.2 | MIT | VYaml |

## 图像库迁移记录（2026-12-07）

Flint 0.4.0 及之前使用 SixLabors.ImageSharp 3.1.12，原因是 ImageSharp 自 3.2.0 起
在 Release 构建强制校验商业许可 key，而 3.1.12 带 6 条已公告漏洞
（4 High + 2 Moderate，集中在 TIFF 解码/编码、ICC CLUT、HistogramEqualization），
构成「升级被许可阻断、留旧版带漏洞」的死结。当时的缓解是解码格式白名单
（PNG/JPEG/GIF/WebP/BMP）把 TIFF 等不可达解码器排除在攻击面之外。

2026-12-07 迁移到 ImgCs（0.1.0，2026-12-08 升级 0.2.0，2026-12-09 升级 0.3.0，2026-12-16 升级 0.4.0；MIT，纯托管，NativeAOT 兼容，零第三方运行时依赖），
同时：

- 移除 `SixLabors.ImageSharp` 包引用与 `Directory.Build.props` 中为该版本登记的
  6 条 `NuGetAuditSuppress`（压制条目随包引用一起删除，不再全局压制任何公告）
- 移除 `LICENSES/Apache-2.0.txt`（此前仅为满足 ImageSharp 的 Apache 2.0 再分发
  声明而收录；其余运行时不依赖 Apache-2.0 许可的组件）
- 保留解码白名单（13 种格式 → 5 种允许格式），TIFF/QOI/TGA/PBM/ICO 等解码器
  仍不可达

已知行为差异（迁移与 0.2.0/0.3.0/0.4.0 适配后登记）：

- 缩放与编码产物字节全部变化（重采样内核从浮点 Lanczos3 换为 Q16 定点两趟实现），
  站点指纹 URL 与 `--cache` 缓存首轮全量失效
- 图像编码不回写 EXIF/XMP。EXIF Orientation 由解码器转正：0.3.0 起 JPEG（APP1）、
  PNG（eXIf）、WebP（EXIF）都声明 `ApplyOrientation` 能力，像素在解码时按 EXIF 2.32
  的 1..8 语义重排、产物方向归一化为 1。EXIF 其余标签与 XMP 不保留（站点展示无价值且
  含定位隐私）
- ICC 色彩配置由编码器按容器规范写回（JPEG APP2、PNG iCCP、WebP VP8X/ICCP），
  0.3.0 起三种容器全部保留；只写 RGB 色彩空间的 profile，CMYK/灰度 profile 与解码
  后的 RGB 像素不匹配，丢弃
- 16 位 PNG 解码后按 8 位输出（0.3.0 具备 16 位直出能力，Flint 不启用：网页展示无
  肉眼差异而产物体积翻倍）
- 截断/损坏的 JPEG：imgcs 严格拒绝（旧 ImageSharp 能解码出部分图像）。资产管线在
  `FailOnProcessingError=false`（默认）时回退直通原图，构建不失败但该图不被优化
- 灰度 JPEG 重编码为彩色 JPEG（YCbCr 4:4:4），体积约 +48%（400×300 样本 6769 B
  对旧实现 4577 B），像素值不变、视觉无差异。0.3.0 的 Gray8 直写可消除该体积差，
  但缩放内核在非 4 字节布局上走标量实现，全链路反而更慢（Flint 实测 1600×1200
  JPEG 解码+缩放+编码：Rgb24 58.8 ms 对 RGBA8 39.9 ms），故不启用
- JPEG 编码固定 4:4:4 色度（基线默认 4:2:0）。保持 4:4:4 的原因：imgcs 的 4:2:0
  色度路径弱于基线（PIL 标准解码：JPEG 源纯色 31-47 dB 对基线 50-99 dB，棋盘
  22.3 对 43.2 dB）。4:4:4 下照片 PSNR 与基线持平（46.2 对 46.3 dB）、体积 +5%
  （3840×2160 样本 740 KB 对 705 KB），PNG 源纯色图从 16.4 dB 提升到 52.9 dB
- WebP 有损编码：0.2.0 质量追平基线（照片样本 43.5 对 43.4 dB），q85 档体积比基线
  高约 67%（356 KB 对 213 KB）；ADR-026 按 q75 判定的体积与 PSNR 在发布判据内
- 动画容器（GIF / APNG / 动画 WebP）：无尺寸变换且输出原格式时直通原字节，保留帧、
  延迟与循环次数；同格式有变换时逐帧变换后按容器重建，0.3.0 起按变化矩形做帧差编码
  （4 帧 100×100 局部变化语料实测：GIF 909→387 B、APNG 1376→626 B、动画 WebP
  686→434 B）；循环次数统一由 `TryReadAnimationInfo` 从源容器读取
  （GIF NETSCAPE2.0 / APNG acTL / 动画 WebP ANIM）
- CMYK/YCCK JPEG 自 0.2.0 起支持（ADR-033），与基线解码结果一致；算术编码、
  12 位 JPEG 仍不受支持，资产管线回退直通原图、模板变换抛出可操作错误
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

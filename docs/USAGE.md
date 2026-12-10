# Flint 使用指南

## 目录

1. [安装](#安装)
2. [创建站点](#创建站点)
3. [目录结构](#目录结构)
4. [配置文件](#配置文件)
5. [内容编写](#内容编写)
6. [模板语法](#模板语法)
7. [命令参考](#命令参考)
8. [开发服务器](#开发服务器)
9. [构建部署](#构建部署)

---

## 安装

### 预编译二进制（推荐）

从 [Releases](https://github.com/yuebo119/Flint/releases/latest) 下载对应平台文件，单文件、无运行时依赖。各平台文件名与体积见 README 的[安装表](../README.md#安装)。

```bash
# Linux x64（arm64 换文件名）
curl -LO https://github.com/yuebo119/Flint/releases/download/v0.4.2/Flint-v0.4.2-linux-x64
chmod +x Flint-v0.4.2-linux-x64
sudo mv Flint-v0.4.2-linux-x64 /usr/local/bin/flint

# macOS Apple Silicon（Intel 用 -osx-x64；浏览器下载时需去隔离属性）
curl -LO https://github.com/yuebo119/Flint/releases/download/v0.4.2/Flint-v0.4.2-osx-arm64
chmod +x Flint-v0.4.2-osx-arm64
sudo mv Flint-v0.4.2-osx-arm64 /usr/local/bin/flint
xattr -d com.apple.quarantine /usr/local/bin/flint
```

Windows 下载 `Flint-v0.4.2-win-x64.exe`，放进 PATH 中的任意目录。

系统要求：Windows 10/11 x64；Linux glibc 2.35+（Ubuntu 22.04+，Alpine 不可用）；macOS 15+。

### 从源码构建

需要 .NET SDK 11.0.100+ 与 Git。

```bash
git clone https://github.com/yuebo119/Flint.git
cd Flint

# Windows——必须显式 -p:PublishAot=true，否则产出非 AOT 单文件（体积约翻倍）
dotnet publish src/Flint.Cli -c Release -r win-x64 -p:PublishAot=true -o ./publish

# Linux / macOS（arm64 换 RID：linux-arm64 / osx-arm64）
dotnet publish src/Flint.Cli -c Release -r linux-x64 -o ./publish
```

### 添加到 PATH

源码构建的产物在 `./publish`，可执行文件名为 `Flint`（Linux/macOS）。链接成小写 `flint` 更符合 Unix 习惯：

```bash
# Linux / macOS
sudo ln -s "$PWD/publish/Flint" /usr/local/bin/flint

# Windows PowerShell（持久化到用户 PATH）
$userPath = [Environment]::GetEnvironmentVariable("Path", "User")
[Environment]::SetEnvironmentVariable("Path", "$userPath;$PWD\publish", "User")
```

### 验证安装

```bash
flint version        # 单行版本
flint version -v     # 附运行时/操作系统/架构
```

输出示例:

```
Flint v0.4.2 (.NET 11)
```

`-v` 输出:

```
Flint v0.4.2
运行时: .NET 11.0.0
操作系统: Microsoft Windows 10.0.19045
架构: X64
```

---

## 创建站点

### 创建新站点

```bash
flint new site my-blog
cd my-blog
```

这会创建以下目录结构：

```
my-blog/
├── archetypes/
│   └── default.md
├── content/
├── layouts/
│   └── _default/
│       ├── baseof.html
│       ├── list.html
│       └── single.html
├── static/
└── Flint.toml
```

### 创建新内容

```bash
# 创建文章
flint new content posts/hello-world.md

# 使用指定模板
flint new content posts/tutorial.md --kind tutorial
```

---

## 目录结构

```
my-site/
├── archetypes/          # 内容模板 (archetype)
│   └── default.md       # 默认模板
├── assets/              # 需要处理的资源
│   ├── scss/            # SCSS/Sass 文件
│   └── js/              # JavaScript 文件
├── content/             # Markdown 内容
│   ├── posts/           # 博客文章
│   ├── pages/           # 独立页面
│   └── _index.md        # 首页内容
├── data/                # 数据文件 (YAML/TOML/JSON)
├── layouts/             # 模板文件
│   ├── _default/        # 默认模板
│   │   ├── baseof.html  # 基础模板
│   │   ├── list.html    # 列表模板
│   │   └── single.html  # 单页模板
│   └── partials/        # 部分模板
├── static/              # 静态文件 (直接复制)
├── themes/              # 主题目录
└── Flint.toml          # 站点配置
```

### 目录说明

| 目录 | 说明 |
|------|------|
| `archetypes/` | 内容模板，用于 `flint new content` 命令 |
| `content/` | Markdown 内容文件 |
| `layouts/` | HTML 模板文件 |
| `static/` | 静态资源，直接复制到输出目录 |
| `data/` | 数据文件，可在模板中访问 |
| `themes/` | 主题目录 |

---

## 配置文件

支持 TOML、YAML、JSON 三种格式，自动检测 `Flint.toml`、`Flint.yaml`、`Flint.json`。

### 基本配置

```toml
# Flint.toml
baseURL = "https://example.com/"
title = "我的博客"
languageCode = "zh-cn"
theme = "my-theme"
```

### 站点参数

```toml
[params]
  author = "作者名"
  description = "站点描述"
  keywords = ["博客", "技术"]
```

### 菜单配置

```toml
[menu]
  [[menu.main]]
    name = "首页"
    url = "/"
    weight = 1
  [[menu.main]]
    name = "文章"
    url = "/posts/"
    weight = 2
  [[menu.main]]
    name = "关于"
    url = "/about/"
    weight = 3
```

### 分类系统

```toml
[taxonomies]
  tag = "tags"
  category = "categories"
```

### 输出格式

```toml
[outputs]
  home = ["HTML", "RSS", "JSON"]
  section = ["HTML", "RSS"]
  page = ["HTML"]
```

### 多语言（0.4.0）

```toml
[languages.en]
languageName = "English"
weight = 1

[languages.zh-cn]
languageName = "简体中文"
weight = 2
```

- **默认语言**：`weight` 最小的语言；无后缀内容文件归属默认语言，URL 无语言前缀
- **翻译副本**：同目录同逻辑名加语言后缀（`hello.zh-cn.md` 是 `hello.md` 的
  zh-cn 副本），输出到 `/zh-cn/posts/hello/`（语言目录前缀 + 逻辑名 URL）
- **模板接口**：`page.language`、`page.is_translated`、`page.translations`
  （每项含 `language`/`language_name`/`permalink`）、`site.is_multilingual`、
  `site.languages`（weight 升序）
- **i18n 文案**：`i18n/<语言码>.toml`（也支持 yaml/json），按当前页面语言取表
  （含 zh-cn→zh 主段回退），`{{ "key" | i18n }}` 消费
- **已知限制**：Scriban 兼容引擎的 i18n 查表用默认语言表（多语言新站点推荐
  Liquid 引擎）；per-language baseURL 与 hreflang 自动注入不在 0.4.0 范围

### 环境变量覆盖

配置项可通过环境变量覆盖，格式: `Flint_<KEY>`

```bash
export Flint_BASEURL="https://staging.example.com/"
export Flint_PARAMS_AUTHOR="新作者"
```

---

## 内容编写

### Front Matter

支持 YAML (---), TOML (+++), JSON ({}) 三种格式。

```yaml
---
title: "文章标题"
date: 2026-02-03T10:00:00+08:00
draft: false
tags: ["Go", "Hugo"]
categories: ["技术"]
author: "作者名"
description: "文章摘要"
weight: 10
---

文章内容...
```

### 常用字段

| 字段 | 类型 | 说明 |
|------|------|------|
| `title` | string | 标题 |
| `date` | datetime | 发布日期 |
| `draft` | bool | 是否为草稿 |
| `tags` | []string | 标签列表 |
| `categories` | []string | 分类列表 |
| `author` | string | 作者 |
| `description` | string | 摘要/描述 |
| `weight` | int | 排序权重 |
| `slug` | string | URL 别名 |
| `layout` | string | 指定模板 |

### Markdown 语法

Flint 支持 CommonMark + GFM 扩展：

- 标题、段落、列表
- 代码块（带语法高亮）
- 表格
- 任务列表
- 自动链接
- 删除线

---

## 模板语法

Flint 支持双模板引擎：新站点默认 Fluid（Liquid 语法，`.liquid` 模板），
Hugo 主题兼容走 Scriban（`.html` 模板）。语法差异与选型见 `TEMPLATE-STANDARD.md`
与 `LIQUID-GUIDE.md`。

### 变量访问

```html
<!-- 页面变量 -->
{{ page.title }}
{{ page.date }}
{{ page.content }}

<!-- 站点变量 -->
{{ site.title }}
{{ site.base_url }}
{{ site.params.author }}
```

### 条件判断

```html
{{ if page.draft }}
  <span class="badge">草稿</span>
{{ end }}

{{ if page.tags && page.tags.size > 0 }}
  <div class="tags">
    {{ for tag in page.tags }}
      <a href="/tags/{{ tag | string.downcase }}/">{{ tag }}</a>
    {{ end }}
  </div>
{{ end }}
```

### 循环遍历

```html
{{ for post in site.regular_pages }}
  <article>
    <h2><a href="{{ post.permalink }}">{{ post.title }}</a></h2>
    <time>{{ post.date | date.to_string "%Y-%m-%d" }}</time>
  </article>
{{ end }}
```

### 模板继承

```html
<!-- layouts/_default/baseof.html -->
<!DOCTYPE html>
<html>
<head>
  <title>{{ block "title" }}{{ site.title }}{{ end }}</title>
</head>
<body>
  {{ include "partials/header.html" }}
  <main>
    {{ block "main" }}{{ end }}
  </main>
  {{ include "partials/footer.html" }}
</body>
</html>
```

```html
<!-- layouts/_default/single.html -->
{{ extends "_default/baseof.html" }}

{{ block "title" }}{{ page.title }} | {{ site.title }}{{ end }}

{{ block "main" }}
  <article>
    <h1>{{ page.title }}</h1>
    {{ page.content }}
  </article>
{{ end }}
```

### Partial 模板

```html
<!-- 简单引用 -->
{{ include "partials/header.html" }}

<!-- 传递参数 -->
{{ include "partials/card.html" item: post }}
```

---

## 命令参考

### flint new - 创建新项目

```bash
flint new site <name>              # 创建新站点
flint new content <path>           # 创建新内容
flint new content <path> --kind <archetype>  # 使用指定模板
```

### flint build - 构建站点

```bash
flint build [选项]
```

| 选项 | 简写 | 默认值 | 说明 |
|------|------|--------|------|
| `--source` | `-s` | `.` | 源目录 |
| `--output` | `-o` | 站点 `publishDir`，未配置则 `public` | 输出目录 |
| `--minify` | `-m` | false | 三层压缩：CSS 资产（lightningcss 优先）、JS 资产（esbuild 在场走 esbuild、缺席走内置压缩）、输出 HTML（保护 pre/textarea/script/style 内部空白，0.4.0 起） |
| `--drafts` | `-D` | false | 包含草稿内容 |
| `--future` | `-F` | false | 包含未来日期的内容 |
| `--clean` | - | false | 构建前清理输出目录（拒绝与源内容目录重叠的输出目录） |
| `--cache` | - | **true** | 持久缓存总开关（历史开关，语义等同默认开启，保留以兼容旧脚本） |
| `--no-cache` | - | false | 禁用持久缓存（内容 blob、资产索引、输出写盘跳过全部不读写） |
| `--missing-layout` | - | `error` | 缺模板时的处理：`error` 构建失败 / `skip` 跳过该页 |
| `--verbose` | `-v` | false | 详细输出（根命令与子命令均可） |

**持久缓存（2026-12-09 起默认开启）**：缓存在源目录 `.flint-cache/`（`content.blob` 原始内容字节、`assets.blob` 资产索引、`output.blob` 输出写盘索引，附带自包含 `.gitignore`，不会进入 `git status`）。默认构建即复用：未变化文件免读盘重解析、未变化资产免解码重编码、未变化产物免写盘（渲染照常执行）。实测万页语料重复构建 3.30s → 0.46s（缓存全命中口径）。

- 关闭路径：`--no-cache` 或站点配置 `[build] cache = false`
- 写盘跳过带产物 mtime/size 校验：产物被外部改坏或替换后会被重写
- 监视模式（`serve`）自动排除 `.flint-cache/`，构建写缓存不会自触发
- 已知边界：同一文件系统时间片内、同长度的内容改写可能漏检（NTFS 时间片下编辑器原子替换场景）；强制重建时用 `--clean --no-cache` 或删除 `.flint-cache/`
- `--clean` 只绕过写盘跳过（产物已删），缓存索引保留并在本轮重建后刷新

**static 直通（2026-12-09 起默认）**：`static/` 目录原样拷贝到输出根——图片不解码重编码、CSS 不压缩、不生成指纹名（对齐 Hugo 的 static 语义）。`assets/` 仍走处理管线（图片优化、Sass 编译、JS 打包与 `--minify` 压缩）。

- 恢复旧行为（static 图片走图片处理）：站点配置 `[build] optimizeStaticImages = true`
- `--minify` 不作用于 `static/`（对齐 Hugo：static 原样发布）；需要压缩的样式请放 `assets/`
- 同名输出路径时 `static/` 覆盖 `assets/`（此前实现与文档相反，已修正）

**模板转义（安全）**：引擎自行拼接 HTML 的属性位（`src`/`srcset`/`sizes`/`alt`/代码块 `class`）恒常做 HTML 属性编码。`safeHTML`/`safe_html` 等过滤器返回显式 SafeString 类型。`[security] autoEscapeTemplates = true` 开启严格转义（默认 false）：Title/Description/Params/菜单名等**文本字段**在模板取值时按 HTML 实体转义（`& < > " '`），`.Content`/`summary`/`inner` 等已渲染 HTML 与 SafeString 原样输出。两个模板引擎都没有 Go html/template 的上下文分析能力，整站强制转义会把正文二次编码，故默认关闭，仅建议内容全部来自数据的站点开启。

**构建警告**（不阻断构建，输出在"警告 (N)"段）：

| 代码 | 触发条件 | 含义 |
|------|----------|------|
| `FM001` | 正文首行是 `---`/`+++` 且其后没有配对分隔符 | 疑似未闭合 front matter，元数据被当作正文，`title`/`draft`/`date` 等不会生效（页标题会退化为文件名）。补上结束分隔符即可 |
| `FM002` | 解码后的正文出现替换字符 U+FFFD | 疑似非 UTF-8 编码，正文会乱码。另存为 UTF-8 即可 |
| `CACHE001` | `.flint-cache/` 写入失败 | 本次产物不受影响，下次构建会退化为全量重读 |

### flint serve - 开发服务器

```bash
flint serve [选项]
```

| 选项 | 简写 | 默认值 | 说明 |
|------|------|--------|------|
| `--source` | `-s` | `.` | 源目录 |
| `--port` | `-p` | `1313` | 服务器端口 |
| `--host` | - | `localhost` | 绑定地址（默认仅本机） |
| `--open` | - | true | 自动打开浏览器（`-o` 归 build --output，serve 不占用） |
| `--livereload` | `-l` | true | 启用热重载 |
| `--drafts` | `-D` | true | 包含草稿内容 |
| `--cache` | - | **true** | 持久缓存（与 `build` 同址同语义；历史开关，语义等同默认开启） |
| `--no-cache` | - | false | 禁用持久缓存 |
| `--verbose` | `-v` | false | 详细输出（根命令与子命令均可） |

### flint version - 版本信息

```bash
flint version
```

---

## 开发服务器

### 启动服务器

```bash
flint serve
```

默认在 `http://localhost:1313` 启动，自动打开浏览器。

### 热重载

修改内容或模板文件后，浏览器会自动刷新。

### 自定义端口

```bash
flint serve --port 8080
```

---

## 构建部署

### 构建生产版本

```bash
flint build
```

输出到 `public/` 目录。

### 构建选项

```bash
# 压缩输出
flint build --minify

# 包含草稿
flint build --drafts

# 清理后构建
flint build --clean

# 组合使用
flint build --clean --minify
```

### 部署

将 `public/` 目录部署到任意静态托管服务：

- GitHub Pages
- Netlify
- Vercel
- Cloudflare Pages
- 任意 Web 服务器

---

*文档更新日期：2026-02-06*

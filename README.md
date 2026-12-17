<div align="center">

# WinFinder

**macOS 灵感 · 100% 连续曲率平滑圆角 · 对标 OneCommander Pro / Directory Opus Pro 的现代化 Windows 文件管理器**

**A macOS-inspired, 100% continuous-curvature squircle Windows File Manager with OneCommander Pro & Directory Opus Pro power features.**

[下载便携版](#-下载便携版免安装) · [简体中文](#-界面展示) · [English](#-english-overview) · [快捷键速查](#️-快捷键速查) · [构建与测试](#️-构建与测试)

<br/>

<img src="docs/screenshots/hero-light-grid.png" alt="WinFinder 浅色网格视图" width="96%"/>

</div>

---

## 📦 下载便携版（免安装）

前往 **[GitHub Releases 最新版本](https://github.com/clzoc/WinFinder/releases/latest)** 直接下载（Windows 10 / 11 x64，内置 `.NET Framework 4.7.2` 运行环境支持、独立缩略图服务、PDFium、FFmpeg 与 Everything 运行时）：

- **`WinFinder-v0.2.1-x64-Portable.exe`**（推荐）：单文件免安装便携版，双击即用（支持命令行传入目录或文件路径直达并自动选中）。首次运行自动完成 SHA-256 完整性校验并初始化运行环境，后续秒开；在同目录创建空文件 `.portable` 或附带 `--portable-local` 参数可将运行环境保存在可执行文件同级目录（适合 U 盘随身携带）。
- **`WinFinder-v0.2.1-x64-Portable.zip`**：标准绿色解压版，解压后直接运行 `WinFinder.exe`。
- **`SHA256SUMS.txt`**：发行产物 SHA-256 校验值清单。

---

## 📸 界面展示

<table>
  <tr>
    <td width="50%" align="center">
      <img src="docs/screenshots/dark-dual-pane.png" alt="深色双窗格模式"/>
      <br/>
      <sub><b>深色双窗格视图</b> · 同步浏览锁 / 互换窗格 / 文件年龄色点 / 相对大小占比条</sub>
    </td>
    <td width="50%" align="center">
      <img src="docs/screenshots/miller-columns.png" alt="Miller 分栏视图与快速查看"/>
      <br/>
      <sub><b>Miller Columns 分栏视图 + Quick Look Pro</b> · 多级级联浏览与即时预览</sub>
    </td>
  </tr>
  <tr>
    <td width="50%" align="center">
      <img src="docs/screenshots/treemap-analyzer.png" alt="交互式空间占用树图分析"/>
      <br/>
      <sub><b>交互式平滑圆角空间树图分析 (Ctrl+Shift+A)</b> · 点击任意目录区块实时下钻</sub>
    </td>
    <td width="50%" align="center">
      <img src="docs/screenshots/compare-sync.png" alt="双目录对比与双向同步"/>
      <br/>
      <sub><b>双目录对比与双向同步 (Ctrl+Alt+C)</b> · 支持时间戳与 SHA-256 内容比对</sub>
    </td>
  </tr>
  <tr>
    <td width="50%" align="center">
      <img src="docs/screenshots/duplicate-finder.png" alt="三阶段极速重复文件查找与清理"/>
      <br/>
      <sub><b>三阶段极速查重清理 (Ctrl+Shift+D)</b> · 大小分桶 → 首尾采样 → SHA-256 零误报</sub>
    </td>
    <td width="50%" align="center">
      <img src="docs/screenshots/quick-jump.png" alt="快速跳转与命令面板"/>
      <br/>
      <sub><b>快速跳转与命令面板 (Ctrl+P / Ctrl+K)</b> · 聚合最近访问、工作区、收藏与高频命令</sub>
    </td>
  </tr>
</table>

<details>
<summary><b>更多界面：偏好设置与独立缩略图服务诊断 (Ctrl+,)</b></summary>
<br/>
<p align="center">
  <img src="docs/screenshots/preferences-diagnostics.png" alt="偏好设置与缩略图服务诊断" width="520"/>
</p>
</details>

---

## ✨ 核心亮点与功能

### 🎨 Apple 平滑圆角体系 & 3D 矢量文件夹美学
- **全界面 100% 连续曲率平滑圆角（Squircle）**：自研双轴连续曲率平滑圆角算法（`SquircleGeometry` / `SquircleBorder`），从无边框窗口、侧边栏胶囊、列表行、列头、标签页、面包屑、弹窗、复选框到空间树图区块全部告别生硬圆角。
- **3D 矢量分层平滑圆角文件夹（`FolderIconFactory`）**：
  - 支持「**现代蓝 (macOS)**」与「**经典琥珀金**」两种默认文件夹风格实时切换；
  - 右键打上 7 种彩色标签时，**文件夹图标本身同步染色**并在列表、网格、分栏、标签页和面包屑中全局联动；
  - 自动识别目录语义并压印 macOS 风格浮雕徽章（代码 `</>`、图片/素材、归档/构建、下载、桌面、文稿、音乐、视频、云盘、配置等）。
- **网格平滑圆角缩略图裁剪**：文本/代码页、照片、PDF、视频等缩略图自动应用平滑圆角裁剪与微描边，3D 文件夹与透明图标则保留立体悬浮投影。
- **浅色 / 深色 / 跟随系统三主题**：统一 Zinc + Blue 现代色板，200% 高 DPI 锐利渲染。

### 🧭 多窗格、多标签与三视图高效浏览
- **三视图无缝切换**：列表视图（`Ctrl+1`）、可无级缩放网格视图（`Ctrl+2`）、macOS 风格 **Miller Columns 级联分栏视图**（`Ctrl+3`）。
- **双窗格 & 同步浏览锁（Directory Opus Pro 风格）**：支持左右 / 上下分屏（`Ctrl+\`），双窗格顶部控制条提供 **同步浏览锁**（进入同名子目录或返回上级时双侧联动）、**一键互换窗格**（`Ctrl+Shift+S`）、**同步路径至另一窗格**（`Ctrl+=`）及**跨窗格直接复制/移动**。
- **增强多标签页 & 工作区会话**：每个窗格独立多标签（`Ctrl+T` / `Ctrl+W` / `Ctrl+Tab`），支持**锁定标签页（防误关）**、复制标签、关闭其他/右侧标签，以及将整套单/双窗格标签组**保存为命名工作区**，通过 `Ctrl+P` 一键切换。
- **列表视觉增强与分组**：
  - **文件年龄热力色点（File Age Indicator）**：修改日期列左侧按新旧自动标色（24h 内翠绿 / 7 天内天蓝 / 30 天内琥珀 / 1 年内靛蓝 / 更早灰蓝）；
  - **相对大小占比条（Relative Size Bar）**：大小列内嵌克制的平滑圆角占比条，计算文件夹大小后同样自动归一化；
  - **列表分组显示（Group By）**：支持按文件种类、修改日期、文件大小区间、彩色标签实时分组折叠；
  - **扁平视图（`Ctrl+Shift+F`）**、**当前目录即时过滤（`/`）**、**打字即定位（Type-Ahead）**、**右键后退/前进多步历史下拉菜单**。

### ⚡ 专业级文件管理工具集
- **可撤销 / 重做文件操作（`Ctrl+Z` / `Ctrl+Y`）**：支持单文件重命名、批量重命名（含循环互换的两阶段安全回滚）、移动、复制、创建副本（`Ctrl+D`）与新建文件/文件夹的安全撤销。
- **流式异步传输与实时进度浮条**：128 KB 分块流式复制/移动，右下角非阻塞平滑圆角浮条实时显示文件名、百分比、传输速率（`MB/s`）与取消按钮（取消自动清理半成品）。
- **跨目录暂存篮（Drop Basket，`Ctrl+B`）**：跨目录、跨磁盘收集分散文件至右下角浮动暂存篮，导航至目标目录后一键「复制到此处」「移动到此处」或「打包为 ZIP」。
- **交互式空间占用树图分析器（`Ctrl+Shift+A`）**：递归统计目录体积并以平滑圆角 Squarified Treemap 展示占用分布，点击任意目录区块实时下钻，右侧联动 Top 占用排行。
- **双目录对比与双向同步（`Ctrl+Alt+C`）**：支持递归扫描、大小/时间戳与可选 SHA-256 内容比对，彩色徽章区分差异，一键「左 → 右」「右 → 左」或「双向合并（保留较新）」。
- **三阶段极速重复文件查找与清理（`Ctrl+Shift+D`）**：大小分桶 → 首尾 8 KB 采样哈希 → 完整流式 SHA-256 校验（零误报），提供「保留最新 / 最旧 / 最短路径」智能一键勾选，通过回收站安全清理。
- **批量重命名（`Ctrl+M`）**：支持正则表达式/字面查找替换、前后缀、补零编号、大小写转换、实时冲突检测与两阶段防死锁循环互换。
- **内置批量图片转换与等比缩放**：右键单张/多张图片一键互转 **PNG / JPEG / BMP / TIFF / GIF**，支持 JPEG 质量调节、限制最大边长或按百分比缩放，并接入撤销栈。
- **Quick Look Pro 快速查看（`Space`）**：
  - 代码/配置文件**亮暗双主题语法高亮**；
  - **ZIP 压缩包免解压直览**内部文件树与压缩率；
  - **PDF 多页翻页预览**与 **SVG 高清矢量渲染**；
  - 图片 **EXIF 设备/拍摄时间/DPI** 元数据、文件夹异步递归大小统计、按需 **SHA-256 / MD5 校验哈希**一键复制。
- **压缩解压、硬链接与全局搜索**：内置 ZIP 压缩/防 Zip-Slip 安全解压、NTFS 硬链接创建、Everything SDK 毫秒级全局搜索（自动回退本地递归搜索）与彩色标签集合视图。

### 🧩 独立缩略图服务架构
- 独立 `WinFinder.Thumbnailer.Service`（Named Pipe IPC + 磁盘缓存 + 视口优先级队列），隔离图像与视频解码器进程（PDFium / SharpVectors SVG / FFmpeg HEIC·AVIF·WebP·Video / Windows Shell 回退），并在 `Ctrl+,` 诊断面板中实时展示服务健康度、解码能力状态与磁盘缓存一键清理。详见 [缩略图架构](THUMBNAIL_ARCHITECTURE.md)。

---

## ⌨️ 快捷键速查

| 快捷键 | 功能说明 | 快捷键 | 功能说明 |
| :--- | :--- | :--- | :--- |
| `Ctrl+P` / `Ctrl+K` | 快速跳转与命令面板（`>` 筛选命令） | `Space` | 开关 Quick Look Pro（点图进高清灯箱） |
| `Ctrl+1` / `2` / `3` | 切换列表 / 网格 / Miller 分栏视图 | `Ctrl+\` | 开关双窗格模式 |
| `Ctrl+Shift+S` | 互换左右窗格目录 | `Ctrl+=` | 同步另一窗格至当前目录 |
| `Ctrl+T` / `Ctrl+W` | 新建 / 关闭当前标签页 | `Ctrl+Shift+T` | 恢复刚关闭的标签页 |
| `Ctrl+Tab` / `Alt+1~9` | 循环切换 / 直达第 1–9 个标签页 | `F9` / `Ctrl+Shift+E` | 显示/隐藏左侧边栏 |
| `Ctrl+F` | 聚焦搜索框（`↓` 直选首个结果） | `/` | 打开当前目录即时过滤条 |
| `Ctrl+Shift+F` | 切换扁平视图（展开所有子目录） | `Ctrl+L` / `Alt+D` | 编辑路径栏（`Tab` 自动补全） |
| `Alt+←` / `→` / `↑` | 后退 / 前进 / 上一级（自动记忆位置） | `Ctrl+Enter` | 新标签打开文件夹 / 搜索结果定位所在目录 |
| `Ctrl+Z` / `Ctrl+Y` | 撤销 / 重做文件操作 | `Ctrl+D` | 原地创建副本 |
| `F2` / `Ctrl+M` | 原地重命名（`F2` 切选区 / `Tab` 下一项）/ 批量重命名 | `Ctrl+V` / `Ctrl+Shift+V` | 粘贴文件或截图 `.png` / 粘贴文本为 `.txt` |
| `Ctrl+B` | 加入跨目录暂存篮 | `Ctrl+Shift+I` | 反选 |
| `Ctrl+Alt+C` | 文件夹对比与双向同步 | `Ctrl+Shift+D` | 重复文件智能查重 |
| `Ctrl+Shift+A` | 交互式空间占用树图分析 | `Ctrl+,` | 偏好设置与缩略图诊断 |
| `Ctrl+Shift+.` / `Ctrl+H` | 显示/隐藏隐藏文件 | `Ctrl+Shift+N` | 新建文件夹并立即原地重命名 |

---

## 🛠️ 构建与测试

### 环境要求
- Windows 10 / 11 (x64)
- .NET Framework 4.7.2 Developer Pack
- Visual Studio 2022 或更高版本 / MSBuild（x64 平台）

### 编译与运行单元测试
```powershell
git clone https://github.com/clzoc/WinFinder.git
cd WinFinder

# 编译 Release x64（包含主程序、独立缩略图服务、图像/视频 Worker 与测试套件）
msbuild WinFinder.sln /p:Configuration=Release /p:Platform=x64 /m

# 运行全部单元测试（36 项核心引擎与几何测试）
.\WinFinder.Tests\bin\x64\Release\WinFinder.Tests.exe

# 启动 WinFinder
.\bin\x64\Release\WinFinder.exe

# 打包单文件便携版（同时输出 Portable.exe、Portable.zip 与 SHA256SUMS.txt 至 dist/）
powershell -ExecutionPolicy Bypass -File .\scripts\package-single-exe.ps1 -Version 0.2.1
```

> **提示**：
> - `Everything64.dll` 与 `pdfium.dll` 已随 `Native/` 提供并在构建时自动复制到输出目录；
> - 如需启用视频与 HEIC/AVIF 独立解码，可将 `ffmpeg.exe` / `ffprobe.exe` 放置于 `Tools/ffmpeg/` 目录（参见 [缩略图架构](THUMBNAIL_ARCHITECTURE.md)）。

### 相关文档
- [架构概述](ARCHITECTURE.md)
- [缩略图架构](THUMBNAIL_ARCHITECTURE.md)
- [贡献指南](CONTRIBUTING.md)

---

## 🌍 English Overview

**WinFinder** is a modern, macOS-inspired file manager for Windows built with WPF (.NET Framework 4.7.2), combining **100% continuous-curvature Apple squircle geometry** with **OneCommander Pro** and **Directory Opus Pro** power workflows.

### Key Highlights
- **100% Smooth Squircle Design & 3D Vector Folders**: Custom dual-axis continuous-curvature squircle engine (`SquircleGeometry` / `SquircleBorder`) across every window, pill, list row, header, tab, dialog, checkbox, and treemap tile; high-DPI vector 3D folders (`MacBlue` & `ClassicAmber`) with 7-color live folder tinting and embossed semantic glyphs.
- **3 Views & Dual-Pane Power**: List (`Ctrl+1`), Zoomable Grid with squircle thumbnail clipping (`Ctrl+2`), and cascading **Miller Columns** (`Ctrl+3`); Dual-Pane mode (`Ctrl+\`) with **Sync Navigation Lock**, Swap Panes (`Ctrl+Shift+S`), and Match Other Pane (`Ctrl+=`).
- **Tabs, Workspaces & Visual Cues**: Per-pane multi-tabs with Tab Locking and persistent Workspace Sessions; **File Age heat dots**, **Relative Size bars**, **Group By** (Kind / Date / Size / Tag), Flat View (`Ctrl+Shift+F`), Instant Quick Filter (`/`), and Type-Ahead typing jump.
- **Built-In Pro Suite**:
  - **Interactive Squircle Treemap Disk Space Analyzer** (`Ctrl+Shift+A`) with click-to-drill-down;
  - **Folder Compare & Bidirectional Sync** (`Ctrl+Alt+C`) with optional SHA-256 comparison;
  - **3-Stage Duplicate File Finder** (`Ctrl+Shift+D`: Size → 8 KB Head/Tail Hash → Full SHA-256, zero false positives);
  - **Cross-Folder Drop Basket** (`Ctrl+B`), **Undo/Redo** (`Ctrl+Z`/`Ctrl+Y`), **Streaming Copy/Move Progress Pill**, **Batch Rename** (`Ctrl+M`), and **Batch Image Converter & Resizer** (PNG/JPEG/BMP/TIFF/GIF);
  - **Quick Look Pro** (`Space`): theme-aware syntax-highlighted code preview, direct ZIP archive peeking, multi-page PDF flipper, SVG rendering, EXIF metadata, recursive folder size, and SHA-256/MD5 hashing;
  - **Quick Jump & Command Palette** (`Ctrl+P`) and **Preferences & Thumbnailer Service Diagnostics** (`Ctrl+,`).

### Portable Download & Build
- **Prebuilt Portable Binaries**: Download `WinFinder-v0.2.1-x64-Portable.exe` (single-file portable, double-click to run, supports CLI folder/file path launch and `--portable-local` / `.portable` USB mode) or `WinFinder-v0.2.1-x64-Portable.zip` from [GitHub Releases](https://github.com/clzoc/WinFinder/releases/latest).

```powershell
git clone https://github.com/clzoc/WinFinder.git
cd WinFinder
msbuild WinFinder.sln /p:Configuration=Release /p:Platform=x64 /m
.\WinFinder.Tests\bin\x64\Release\WinFinder.Tests.exe
powershell -ExecutionPolicy Bypass -File .\scripts\package-single-exe.ps1 -Version 0.2.1
```

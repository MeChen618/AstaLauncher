# AstaLauncher

[![Build](https://github.com/MeChen618/AstaLauncher/actions/workflows/build.yml/badge.svg)](https://github.com/MeChen618/AstaLauncher/actions/workflows/build.yml)
[![Release](https://github.com/MeChen618/AstaLauncher/actions/workflows/release.yml/badge.svg)](https://github.com/MeChen618/AstaLauncher/actions/workflows/release.yml)

[English](README.md) · 简体中文

专为 **[AstaPS](https://github.com/MeChen618/AstaPS)**（原神 **7.3.0** 研究与保存用本地服务端）打造的 Windows 原生 GPU 硬件加速单窗口桌面启动器。基于 WPF 开发，使用 Windows 自带 `.NET Framework 4.8` 编译，单文件免额外运行库，内置中英双语界面。

> [!NOTE]
> 本项目仅供离线研究、学习与技术保存使用，与米哈游 / HoYoverse 没有任何关联、背书或合作关系，禁止任何商业用途。

---

## 核心特性

- **首次启动双语选择 & 全界面实时切换**：首次打开自动弹出中/英语言选择界面，随时可在 **设置 → 客户端与目录 → 界面语言** 中免重启即时切换。
- **GitHub AstaPS 拉取与运行环境一键部署中心**：
  - 实时读取 GitHub Releases（默认 `MeChen618/AstaPS`，支持自定义 Fork 仓库与国内下载加速通道 `gh-proxy.com` / `ghfast.top`），一键拉取预编译好的 `.jar` 服务端。
  - 一键自动下载并免安装配置便携版 **Adoptium Temurin Java 21 (JRE x64)**、**MongoDB 7.0 LTS Community Server**（与 AstaPS `mongo:7.0` 一致，实测兼容 Windows 10/11）、**AstaPS-Resource 7.3.0 资源包**（`resources.zip` 直读免解压）以及开箱即用的 `config.json`（自动注册 + 最高权限 `["*"]` + `8088 / 22101` 端口）。
- **内置 CN + OS 双版本 7.3.0 补丁 & 官服无损还原**：
  - 国服（`CN 7.3.0`）与国际服（`OS 7.3.0`）两份 `Astrolabe.dll` 补丁均直接内嵌于 `AstaLauncher.exe` 内部。
  - 自动识别 `YuanShen.exe`（国服）与 `GenshinImpact.exe`（国际服），启动游戏前自动计算 SHA-256 备份官服原文件至 `backups\official\` 并注入对应补丁，退出游戏后自动无损还原并校验完整性（支持异常退出后重启自动提示还原）。
- **官方 7.3.0 Sophon 高速下载 & 已有客户端免下载定位**：
  - 已有本地 7.3.0 原神客户端时，一键选择游戏目录即可直接匹配，无需重复下载。
  - 若尚未安装客户端，可直接接入官方国服 / 国际服 **7.3.0 Sophon** 分块分发源，内置 64 位 `libzstd.dll` 实现 8 线程边下边解压直出游戏目录与块级 MD5 校验。
- **单窗口全集成体验**：
  - 内置 2K（`2560×1440`）双缓冲无缝循环背景视频引擎与 2.5D 鼠标视差，支持自定义 `MP4 / WMV / GIF / PNG / JPG`。
  - 所有功能均集成在同一无边框窗口内：UTF-8 **服务端实时控制台**、**AstaPS 部署中心**、**补丁与备份中心**、**偏好设置**、主按钮悬停服务端扩展卡以及 **`≡` 悬停快捷菜单**。

---

## 环境要求

| 项目 | 要求 |
| --- | --- |
| 操作系统 | Windows 10 / Windows 11（64 位） |
| 启动器运行库 | `.NET Framework 4.8`（Windows 10 / 11 系统自带，无需额外安装） |
| 服务端运行环境 | Java 21 + MongoDB 7.0.x LTS（可直接在启动器内 **部署中心** 一键便携下载配置，无需手动装环境） |
| 游戏客户端 | 原神 **7.3.0** — 国服（`YuanShen.exe`）或国际服（`GenshinImpact.exe`） |

---

## 使用教程

### 第一步：获取或编译 `AstaLauncher.exe`

- **方式一：从源码一键编译（推荐，约 4 秒，无需安装 Visual Studio 或 .NET SDK）**
  ```powershell
  git clone https://github.com/MeChen618/AstaLauncher.git
  cd AstaLauncher
  powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
  ```
  编译完成后会在 `dist\AstaLauncher.exe` 生成可执行程序，并自动复制 `dist\assets\background.mp4`。

- **方式二：直接下载单文件 `AstaLauncher.exe`（推荐普通用户）**
  前往 **[GitHub Releases](https://github.com/MeChen618/AstaLauncher/releases/latest)** 直接下载 `AstaLauncher.exe`，放入任意无特殊权限限制的目录双击即可运行（国服/国际服 7.3.0 补丁、`libzstd.dll` 与 2K 背景视频均已内嵌于单文件内，免解压）。

---

### 第二步：首次启动选择语言

1. 双击运行 `AstaLauncher.exe`。
2. 首次启动会自动弹出语言选择弹窗：
   - **简体中文**：默认预设国服官方 Sophon 7.3.0 下载源与中文语音包；
   - **English (Global Edition)**：默认预设国际服官方 Sophon 7.3.0 下载源与英文语音包。
3. 之后随时可点击右上角 **设置（`⚙`）→ 客户端与目录 → 界面语言** 实时切换中英文，无需重启启动器。

---

### 第三步：一键拉取 GitHub AstaPS 服务端并部署运行环境

如果你是全新目录（尚未安装 Java 21、MongoDB 或 AstaPS 服务端）：

1. 点击主界面右侧功能栏的 **云端下载图标**（`拉取 GitHub AstaPS 与配置环境`），或通过 **`≡` 菜单 → 拉取 GitHub AstaPS 与环境**、**设置 → AstaPS 服务端 → 打开部署中心** 进入。
2. 在 **GitHub AstaPS 编译版拉取** 区域：
   - 仓库默认填 `MeChen618/AstaPS`（也可改为自己的 Fork 仓库 `用户名/仓库名`）。
   - 国内网络如直连 GitHub 较慢，可将 **GitHub 下载加速通道** 切换为 `gh-proxy.com` 或 `ghfast.top`。
   - 下拉框会自动列出所有带预编译 `.jar` 的发行版（默认选中最新版本）。
3. 在 **运行环境检测与一键配置** 区域：
   - 点击右下角金色按钮 **「一键部署全部缺失环境」**，启动器将按顺序全自动完成：
     1. 下载并解压便携版 **Adoptium Java 21 (JRE x64)** → `runtime\java\`
     2. 下载并提取便携版 **MongoDB 7.0 LTS Community** → `runtime\mongodb\`（自动开启随服务端拉起与 `127.0.0.1:27017` 就绪检测）
     3. 下载选中的 **AstaPS 编译版 JAR** → `server\AstaPS-<版本号>.jar`
     4. 下载 **AstaPS-Resource 7.3.0 资源包** → `server\resources.zip`（服务端直接读取压缩包，无需解压数万小文件）
     5. 自动生成/校验 **`server\config.json`**（开启自动注册、默认授予最高权限 `["*"]`、端口 `8088 / 22101`）
   - 也可以针对 Java 21、MongoDB、JAR、资源包或 `config.json` 单独点击右侧按钮安装/更新。

---

### 第四步：定位已有客户端或下载官方 7.3.0 资源

- **本机已有 7.3.0 原神客户端（免重新下载）**：
  1. 点击右下角 **定位已有客户端**（或右侧栏 **文件夹图标** / **设置 → 客户端与目录 → 浏览并匹配**）。
  2. 选择包含 `YuanShen.exe` 或 `GenshinImpact.exe` 的目录（或其上级原神目录均可自动探测）。
  3. 匹配成功后，启动器自动识别 **国服 / 国际服** 并锁定对应的内置 7.3.0 `Astrolabe.dll` 补丁。

- **本机尚未安装客户端**：
  1. 点击右下角 **下载资源**（或 **`≡` → 官方资源 / 客户端下载**）。
  2. 选择 **国服官方** 或 **国际服官方** 7.3.0 Sophon 源、勾选需要的语音包、选择保存目录后即可高速多线程直出游戏目录，下载完成自动匹配。

---

### 第五步：启动服务端与进入游戏（自动备份/还原官服）

1. 将鼠标 **悬停** 在右下角金色 **「开始游戏」** 按钮上方，自动弹出服务端快捷控制卡：
   - **启动 AstaPS 服务端**：自动拉起内置 MongoDB 与 AstaPS 服务端进程。
   - **一键启动（服务端 + 游戏）**：一键先启服务端，就绪后自动备份官服原文件、注入匹配的 CN / OS 7.3.0 补丁并启动游戏。
   - **服务端控制台**：打开内置 UTF-8 实时日志与指令交互终端（关闭控制台面板不会中断后台服务端）。
   - **原版直连启动**：不替换任何补丁，直接以原版状态启动官服客户端。
2. **退出游戏自动无损还原**：
   - 游玩期间保持 `AstaLauncher` 在后台运行即可；游戏关闭后启动器会自动将 `backups\official\` 中备份的官服原文件无损还原并校验 SHA-256。
   - 若游玩途中意外强制关闭了启动器，下次打开启动器时会自动检测到未还原会话并提醒立即还原。

---

### 第六步：自定义背景动画与快捷键

- 点击主界面 **「自定义动画」** 或打开 **设置 → 右侧动画与外观**，可替换为任意本地 `MP4 / WMV / AVI / MOV / GIF / PNG / JPG` 素材，并可调节左侧暗角浓度与星屑特效。
- 点击旁边的 **`⏸ / ▶`** 可随时暂停或继续背景动画。
- 按 **`F11`** 或双击空白背景区域切换全屏；按 **`Esc`** 或点击弹窗外暗色区域快速关闭当前内置面板。

---

## 源码编译与打包

```powershell
# 一键编译 dist\AstaLauncher.exe（自动内嵌 CN/OS 7.3.0 Astrolabe.dll 与 libzstd.dll）
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1

# 打包发布压缩包（输出至 release\AstaLauncher-7.3.0-LauncherOnly.zip 与 Portable.zip）
powershell -NoProfile -ExecutionPolicy Bypass -File .\package.ps1
```

### 目录结构

```text
AstaLauncher/
├── assets/
│   ├── app.ico               # 启动器图标
│   ├── app.manifest          # PerMonitorV2 高分屏清单
│   ├── Astrolabe.dll         # 内置国服 CN 7.3.0 客户端补丁
│   ├── Astrolabe_OS.dll      # 内置国际服 OS 7.3.0 客户端补丁
│   ├── libzstd.dll           # 内置 64 位 Zstd 解压库（用于 Sophon 7.3.0）
│   └── background.mp4        # 默认 2K (2560x1440) 无缝循环背景视频
├── src/
│   ├── Models/               # LauncherConfig、PatchSession 数据模型
│   ├── Services/             # L10n 双语、客户端探测、补丁备份引擎、服务端进程管理、
│   │                         # GitHub/环境部署引擎、官方 Sophon 7.3.0 下载引擎
│   └── UI/                   # 主窗口、单窗口覆层宿主、双缓冲视频宿主与动效
│       └── Panels/           # 首次语言选择、部署中心、服务端控制台、设置、补丁中心、下载与关于面板
├── build.ps1                 # 零依赖 .NET 4.8 x64 一键编译脚本
├── package.ps1               # 轻量版与便携整合包打包脚本
├── LICENSE                   # GNU General Public License v3.0
├── README.md                 # 英文说明与教程
└── README_zh-CN.md           # 简体中文说明与教程
```

---

## 常见问题

- **游戏内登录提示网络异常或进不去门**：先在 **服务端控制台** 确认 AstaPS 已正常启动并监听 `8088`（Dispatch）与 `22101`（Game）端口；若使用国服 7.3.0 客户端，请确保服务端已适配 CN 接口。
- **游戏客户端位于中文路径下**：启动器在应用补丁启动游戏时会自动临时映射纯英文盘符（`subst`）规避路径编码问题，退出游戏后自动卸载，无需手动移动游戏目录。
- **GitHub 拉取服务端或 Java 21 较慢**：在 **AstaPS 部署中心** 中将 **GitHub 下载加速通道** 切换为 `gh-proxy.com` 或 `ghfast.top`，或在 Windows 系统设置中开启本地 HTTP/HTTPS 代理。
- **如何手动还原官服文件**：点击右侧功能栏 **还原图标** 或 **`≡` → 校验并还原官服补丁** 即可随时恢复官服原版状态。

---

## 开源协议

本项目基于 **[GNU General Public License v3.0 (GPL-3.0)](LICENSE)** 协议开源。

## 致谢

- 服务端适配目标：**[AstaPS](https://github.com/MeChen618/AstaPS)**（基于 Grasscutter）。
- 内置客户端补丁（`Astrolabe.dll` / `Astrolabe_OS.dll`，GPL-3.0）源自 `hk4e-patch-universal` 及 AstaPS 社区补丁项目。
- 官方 Sophon 分块解压使用 **Zstandard (`libzstd`)**。

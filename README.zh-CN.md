<div align="center">

# ⚡ Antigravity Token Monitor

**轻量级 Windows 原生 WPF 桌面悬浮球，用于实时汇总 Antigravity 各模型 Token 消耗与缓存命中率。**

[English](README.md) | 简体中文

[![CI](https://github.com/huanshang141/antigravity-token-monitor/actions/workflows/ci.yml/badge.svg)](https://github.com/huanshang141/antigravity-token-monitor/actions/workflows/ci.yml)
[![Release](https://img.shields.io/github/v/release/huanshang141/antigravity-token-monitor?color=34B88A)](https://github.com/huanshang141/antigravity-token-monitor/releases/latest)
[![.NET](https://img.shields.io/badge/.NET-10.0%20WPF-5E8BFF)](https://dotnet.microsoft.com/)
[![Platform](https://img.shields.io/badge/Platform-Windows%2010%2F11-0078D6)](https://www.microsoft.com/windows)
[![License](https://img.shields.io/github/license/huanshang141/antigravity-token-monitor)](LICENSE)

<br />

<img src="docs/images/detail-dark.png" alt="Antigravity Token Monitor - 曜石深灰工作台" width="820" />

</div>

---

## ✨ 核心特性

- **胶囊悬浮球 + 完整数字贴边收起**：常驻桌面不打扰（`Height: 32px`）；拖靠屏幕左/右边缘时自动半收起次要命中率区域，**近 5 小时完整 Token 总数始终 100% 外露**，不会被截断。
- **低资源占用 + 悬停毫秒级响应**：采用 **增量偏移缓存 + 悬停按需差量刷新** 架构（待机 `0%` CPU，悬停差量刷新 `< 1 ms`）。鼠标移入瞬间先用内存数据 0ms 弹出浮卡，同时仅对变化的活跃会话 `Seek` 解析末尾新增行。
- **清晰区分缓存与新增输入**：明确拆列展示 **缓存输入**（`cache_read_tokens`）、**新增输入**（`input_tokens`）与 **模型输出**（`output_tokens`），并提供加权缓存命中率与分模型占比条。
- **无系统边框详情工作台**：左键点击悬浮球（或双击托盘图标）打开一体化自定义标题栏（`WindowChrome` + DWM）详情窗口，支持 **近 5 小时 / 近 24 小时 / 近 7 天 / 全部历史** 多时间窗对比。
- **4 套精选主题**：内置 **曜石深灰**、**瓷白浅色**、**极夜蓝灰**、**暖炭金**，支持全局实时联动切换。
- **现代 WPF 托盘右键菜单**：彻底告别老旧 WinForms 白底菜单，提供与主题联动的实时状态条、矢量图标操作项、内联 4 主题色块以及滑动开关。
- **跨设备开箱即用**：默认自动定位 `%USERPROFILE%\.gemini\antigravity\brain`，支持在界面中手动更改数据目录（支持 `~` 与环境变量展开，选中 `.gemini\antigravity` 父目录也会自动识别其下 `brain`），多屏分辨率变动自动回退可见区域。

---

## 📸 界面预览

| 悬浮球与近 5h 悬停浮卡 | 主题联动自定义托盘菜单 | 瓷白浅色主题工作台 |
| :---: | :---: | :---: |
| <img src="docs/images/pill-and-hover.png" alt="悬浮球与悬停浮卡" width="290" /> | <img src="docs/images/tray-menu.png" alt="自定义 WPF 托盘菜单" width="250" /> | <img src="docs/images/detail-light.png" alt="瓷白浅色主题" width="320" /> |

---

## ⚙️ 工作原理与统计口径

```mermaid
flowchart LR
    A["~/.gemini/antigravity/brain/*/transcript.jsonl"] -->|"校验 mtime + size（未变化直接跳过）"| B["增量偏移缓存"]
    B -->|"Seek(ParsedOffset) + Utf8JsonReader"| C["内存紧凑 TokenRecord 索引"]
    C -->|"60 秒低频自动刷新"| D["桌面悬浮胶囊 (5h 总量 | 命中率)"]
    D -->|"鼠标悬停 (0ms 弹出 + <1ms 差量)"| E["近 5 小时分布浮卡"]
    D -->|"左键点击 / 双击托盘"| F["历史详情工作台 (5h / 24h / 7d / 全部)"]
```

### 统计口径说明

日志中仅 `type == "PLANNER_RESPONSE"` 记录包含 Token 统计字段：

- **总输入** = `input_tokens`（未命中缓存的新增输入）+ `cache_read_tokens`（缓存读取输入）
- **总消耗** = `input_tokens + cache_read_tokens + output_tokens`
- **加权平均缓存命中率** = `sum(cache_read_tokens) / sum(input_tokens + cache_read_tokens)`

---

## 🚀 下载与使用

前往 [**GitHub Releases**](https://github.com/huanshang141/antigravity-token-monitor/releases/latest) 下载最新版本：

| 发行版本 | 适用场景 | 运行依赖 |
| :--- | :--- | :--- |
| **`*-win-x64-standalone.zip`** | 任意 Windows 10/11 电脑（推荐） | **无需安装任何运行库**，解压即用 |
| **`*-win-x64-portable.zip`** | 追求最小体积 | 需本机已安装 [.NET 10 Desktop Runtime (x64)](https://dotnet.microsoft.com/download/dotnet/10.0) |

1. 解压压缩包到任意目录。
2. 双击运行 `AntigravityTokenMonitor.exe`。
3. 拖动悬浮球到屏幕左/右边缘即可自动吸附，悬停查看近 5 小时明细，左键打开历史工作台，右键悬浮球或托盘图标切换主题与设置。

---

## 🔧 跨设备配置说明

- **默认数据路径**：运行时自动通过 `Environment.SpecialFolder.UserProfile` 拼接 `%USERPROFILE%\.gemini\antigravity\brain`。
- **手动配置路径**：可在详情页工具栏点击 **更改目录**，或在托盘菜单点击 **配置数据目录...**。
- **配置文件位置**：`%APPDATA%\AntigravityTokenMonitor\settings.json`。

---

## 🛠️ 从源码构建

环境要求：Windows + [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)。

```powershell
git clone https://github.com/huanshang141/antigravity-token-monitor.git
cd antigravity-token-monitor

# 编译 Release
dotnet build src\AntigravityTokenMonitor\AntigravityTokenMonitor.csproj -c Release

# 运行自动化测试
dotnet run --project tests\AntigravityTokenMonitor.Tests\AntigravityTokenMonitor.Tests.csproj -c Release
```

---

## 📄 开源协议

本项目基于 [MIT License](LICENSE) 开源。

<div align="center">

# ⚡ Antigravity Token Monitor

**A lightweight, native Windows WPF floating monitor for Antigravity token consumption and prompt cache hit rate.**

English | [简体中文](README.zh-CN.md)

[![CI](https://github.com/huanshang141/antigravity-token-monitor/actions/workflows/ci.yml/badge.svg)](https://github.com/huanshang141/antigravity-token-monitor/actions/workflows/ci.yml)
[![Release](https://img.shields.io/github/v/release/huanshang141/antigravity-token-monitor?color=34B88A)](https://github.com/huanshang141/antigravity-token-monitor/releases/latest)
[![.NET](https://img.shields.io/badge/.NET-10.0%20WPF-5E8BFF)](https://dotnet.microsoft.com/)
[![Platform](https://img.shields.io/badge/Platform-Windows%2010%2F11-0078D6)](https://www.microsoft.com/windows)
[![License](https://img.shields.io/github/license/huanshang141/antigravity-token-monitor)](LICENSE)

<br />

<img src="docs/images/detail-dark.png" alt="Antigravity Token Monitor - Obsidian Graphite Workbench" width="820" />

</div>

---

## ✨ Highlights

- **Floating Capsule & Full-Number Edge Docking**: Lives unobtrusively on your desktop (`Height: 32px`). When snapped to the left or right screen edge, only the secondary hit-rate section tucks away — **the complete 5-hour token number always remains 100% visible**.
- **Zero-Wait Hover + Minimal Resource Footprint**: Uses an **Incremental Offset Cache + Lazy Delta-on-Hover** engine (`0%` idle CPU, `< 1 ms` hover refresh). Hovering opens the breakdown immediately from memory and incrementally reads only newly appended log bytes.
- **Distinct Input & Cache Visibility**: Clearly separates **Cached Input** (`cache_read_tokens`), **Uncached Input** (`input_tokens`), and **Output** (`output_tokens`), with weighted cache hit rate and per-model share bars.
- **Borderless Enterprise Workbench**: Click the capsule (or double-click the tray icon) to open a frameless `WindowChrome` + DWM-styled detail window with **5h / 24h / 7d / All-Time** views.
- **4 Curated Themes**: Switch live between **Obsidian Graphite**, **Alabaster Light**, **Midnight Nord**, and **Warm Espresso**.
- **Custom Modern Tray Menu**: Replaces the legacy WinForms context menu with a theme-synced WPF popup featuring live 5h stats, inline theme swatches, and toggle switches.
- **Cross-Device Ready**: Automatically resolves `%USERPROFILE%\.gemini\antigravity\brain`, supports custom directory selection (with `~` and `%ENV%` expansion), and clamps saved window positions safely across multi-monitor setups.

---

## 📸 Visual Gallery

| Floating Capsule & 5h Hover Card | Custom Themed Tray Menu | Alabaster Light Workbench |
| :---: | :---: | :---: |
| <img src="docs/images/pill-and-hover.png" alt="Floating Pill and Hover Card" width="290" /> | <img src="docs/images/tray-menu.png" alt="Custom WPF Tray Menu" width="250" /> | <img src="docs/images/detail-light.png" alt="Alabaster Light Theme" width="320" /> |

---

## ⚙️ How It Works (Architecture)

```mermaid
flowchart LR
    A["~/.gemini/antigravity/brain/*/transcript.jsonl"] -->|"stat mtime + size (skip unchanged)"| B["Incremental Offset Cache"]
    B -->|"Seek(ParsedOffset) + Utf8JsonReader"| C["In-Memory TokenRecord Index"]
    C -->|"60s Low-Freq Timer"| D["Floating Capsule (5h Total | Hit%)"]
    D -->|"Mouse Hover (0ms pop + <1ms delta)"| E["Hover Inspector Card"]
    D -->|"Left Click / Tray Double-Click"| F["Detail Workbench (5h / 24h / 7d / All)"]
```

### Metric Definitions

Only `type == "PLANNER_RESPONSE"` entries carry token telemetry in `transcript.jsonl`:

- **Total Input** = `input_tokens` (uncached new input) + `cache_read_tokens` (cached input)
- **Total Tokens** = `input_tokens + cache_read_tokens + output_tokens`
- **Weighted Cache Hit Rate** = `sum(cache_read_tokens) / sum(input_tokens + cache_read_tokens)`

---

## 🚀 Download & Install

Grab the latest build from [**GitHub Releases**](https://github.com/huanshang141/antigravity-token-monitor/releases/latest):

| Package | Best For | Requirements |
| :--- | :--- | :--- |
| **`*-win-x64-standalone.zip`** | Any Windows 10/11 PC (plug & play) | None — .NET 10 runtime bundled |
| **`*-win-x64-portable.zip`** | Smaller download size | Requires [.NET 10 Desktop Runtime (x64)](https://dotnet.microsoft.com/download/dotnet/10.0) |

1. Extract the `.zip` archive to any folder.
2. Run `AntigravityTokenMonitor.exe`.
3. Drag the floating capsule to either screen edge to dock, hover for the 5-hour breakdown, left-click for full history, or right-click the capsule / tray icon for settings & themes.

---

## 🔧 Configuration & Cross-Device Paths

- **Default Data Directory**: Automatically resolved at runtime via `Environment.SpecialFolder.UserProfile` → `%USERPROFILE%\.gemini\antigravity\brain`.
- **Custom Data Directory**: Click **更改目录** (Change Directory) in the detail workbench or **配置数据目录...** in the tray menu. Both `~` and Windows environment variables (e.g. `%USERPROFILE%`) are supported; selecting the parent `.gemini\antigravity` folder automatically resolves to its `brain` subdirectory.
- **Settings File**: Stored at `%APPDATA%\AntigravityTokenMonitor\settings.json`.

---

## 🛠️ Build from Source

Prerequisites: [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) on Windows.

```powershell
git clone https://github.com/huanshang141/antigravity-token-monitor.git
cd antigravity-token-monitor

# Build Release
dotnet build src\AntigravityTokenMonitor\AntigravityTokenMonitor.csproj -c Release

# Run automated tests
dotnet run --project tests\AntigravityTokenMonitor.Tests\AntigravityTokenMonitor.Tests.csproj -c Release
```

---

## 📄 License

Released under the [MIT License](LICENSE).

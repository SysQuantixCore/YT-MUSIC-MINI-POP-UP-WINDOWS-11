<div align="center">

# 🎵 YouTube Music Player MINI

**A lightweight, native-feeling YouTube Music desktop client built specifically for Windows 11 on .NET 8.0.**

[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4?style=for-the-badge&logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/)
[![Platform](https://img.shields.io/badge/Platform-Windows%2011-0078D6?style=for-the-badge&logo=windows11&logoColor=white)](https://www.microsoft.com/windows)
[![License](https://img.shields.io/badge/License-MIT-green?style=for-the-badge)](LICENSE)
[![Status](https://img.shields.io/badge/Status-Active-success?style=for-the-badge)]()

[Features](#-features) • [Installation](#-installation) • [Building from Source](#-building-from-source) • [Shortcuts](#-keyboard-shortcuts) • [Roadmap](#-roadmap)

</div>

---

## 📖 Overview

**YouTube Music Player MINI** is a minimalist desktop wrapper and audio player designed for users who want their music running smoothly in the background without the heavy RAM overhead of a full browser window. Engineered with **.NET 8.0** and **WebView2**, it blends seamlessly into Windows 11 with Mica/Acrylic styling, global media key support, and system tray integration.

---

## ✨ Features

- **🪶 Ultra-Lightweight Footprint:** Uses a single isolated WebView2 runtime instance—consuming significantly less memory than Chrome or Edge.
- **🪟 Windows 11 Native UI:** Supports rounded corners, dark/light theme synchronization, and Mica/Acrylic backdrop effects.
- **📌 Mini-Player & Always-on-Top:** Compact floating mode that stays pinned above your IDE, browser, or game.
- **⌨️ Hardware Media Key Support:** Full integration with Windows SMTC (System Media Transport Controls) for Play/Pause, Next, Previous, and lock-screen album art overlays.
- **📥 System Tray Minimization:** Minimize directly to the Windows notification area for uninterrupted background playback.
- **🚫 Distraction-Free Experience:** Clean interface focused purely on playback, playlists, and queue management.

---

## 💻 System Requirements

| Component | Minimum Requirement |
| :--- | :--- |
| **OS** | Windows 11 (Build 22000 or higher) / Windows 10 (1809+) |
| **Runtime** | [.NET 8.0 Desktop Runtime](https://dotnet.microsoft.com/en-us/download/dotnet/8.0) *(Not required for self-contained builds)* |
| **Web Runtime** | [Microsoft Edge WebView2 Runtime](https://developer.microsoft.com/en-us/microsoft-edge/webview2/) *(Pre-installed on Windows 11)* |
| **Architecture** | `x64` / `ARM64` |

---

## 🚀 Installation

### Option 1: Portable Release (Recommended)
1. Navigate to the [**Releases**](../../releases) page.
2. Download the latest `YTMusicPlayerMINI-win-x64.zip`.
3. Extract the archive to your preferred directory (e.g., `C:\Tools\YTMusicMini`).
4. Run `YouTubeMusicPlayerMINI.exe`.

### Option 2: Winget *(If published)*
```powershell
winget install YouTubeMusicPlayerMINI

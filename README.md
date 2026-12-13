<div align="center">

# GameFreeze

**Smart, open-source Windows process suspender for gaming — frees CPU & standby RAM without closing your browser tabs or background apps.**

**Умный открытый приостановщик фонового хлама для игр на Windows — освобождает CPU и RAM без закрытия вкладок браузера, рекламы и подписок.**

[![Download](https://img.shields.io/badge/Download-v1.0.0-brightgreen?style=for-the-badge&logo=github)](https://github.com/ravYOLO/GameFreeze/releases/latest)
![Platform](https://img.shields.io/badge/OS-Windows%2010%20%2F%2011-0078D6?style=for-the-badge&logo=windows)
![Tech](https://img.shields.io/badge/.NET%2010-WPF%20%2B%20Win32-512BD4?style=for-the-badge)
[![Stars](https://img.shields.io/github/stars/ravYOLO/GameFreeze?style=for-the-badge&color=yellow)](https://github.com/ravYOLO/GameFreeze/stargazers)
![License](https://img.shields.io/badge/License-MIT-blue?style=for-the-badge)

</div>

---

## Why GameFreeze? / Зачем нужен GameFreeze?

Most "Game Boosters" are bloated adware that **kill** background processes (losing your browser session, tabs, or unsaved work) and run heavy services themselves.

**GameFreeze** solves the problem cleanly with native Windows API (`ntdll.dll` `NtSuspendProcess` / `NtResumeProcess`):

| Feature | GameFreeze | Typical "Game Boosters" | Killing Processes Manually |
| :--- | :---: | :---: | :---: |
| **Keeps all browser tabs & windows intact** | **Yes** | Kills processes | Loses tabs / state |
| **Instant auto-resume on Alt+Tab** | **Yes** | Rare / laggy | Manual reopen |
| **Zero ads, telemetry, or subscriptions** | **Yes (MIT)** | Bloated / paid | N/A |
| **Anti-cheat & Windows OS safe guardrails** | **Yes** | Often risky | Can break system/audio |
| **PID + StartTime crash-recovery journal** | **Yes** | No | No |
| **Standby RAM Trim (`EmptyWorkingSet`)** | **Yes** | Heavy wrappers | No |

### Русское описание

Пока вы играете (например, в **Roblox, CS2, Valorant, Fortnite, Minecraft, Dota 2, GTA V** и любые свои игры), **GameFreeze** автоматически:
1. Находит запущенную игру и **мягко усыпляет (`NtSuspendProcess`)** тяжёлые фоновые процессы (Chrome, Edge, Firefox, Opera GX, Яндекс Браузер, Steam/Epic WebHelper, Wallpaper Engine и др.) — они перестают тратить CPU и GPU, но **не закрываются**.
2. По желанию **сбрасывает кэш памяти (`EmptyWorkingSet`)**, мгновенно освобождая RAM для игры.
3. **Мгновенно размораживает фон при `Alt+Tab`** (чтобы браузер отвечал сразу же) и при выходе из игры.
4. **Не трогает Discord, Telegram и закачки по умолчанию** — звонки и загрузки продолжаются без обрывов (при желании их можно включить галочкой).

---

## Safety Guarantees / Гарантии безопасности

- **Anti-Cheat Safe:** GameFreeze **never injects DLLs** and **never modifies game memory or files**. Only user-chosen background applications are paused.
- **Sacred System Allowlist:** Critical Windows processes (`csrss`, `dwm`, `explorer`, `svchost`, `audiodg`), DPI bypass tools (`winws`, `goodbyedpi`, `TgWsProxy_windows`), anti-cheats (`EasyAntiCheat`, `vgk`, `BEService`), and the active game itself are **hard-blocked from ever being suspended**.
- **Crash-Proof Journal (`%LocalAppData%\GameFreeze\frozen-state.json`):** Stores suspended `(PID, StartTimeUtcTicks, Name)` atomically. On clean exit, Ctrl+Shift+F12, Windows shutdown, or startup after a crash, suspended apps are automatically resumed — and PID reuse timestamps are checked so an unrelated app is never touched.

---

## Quick Start / Быстрый старт

1. Download **`GameFreeze-win-x64-standalone.zip`** (no runtime needed) or **`GameFreeze-win-x64-light.zip`** (.NET 10 Desktop Runtime required) from [**Releases**](https://github.com/ravYOLO/GameFreeze/releases/latest).
2. Extract anywhere and run `GameFreeze.exe`.
3. Select the background app categories you want to freeze (Browsers, Launchers, Live Wallpapers are enabled by default).
4. Launch your game — or press **`Ctrl + Shift + F12`** anytime to toggle freeze manually.

### CLI Mode / Режим командной строки

You can also integrate `GameFreeze.exe` into `.bat` scripts (for example alongside `zapret`):

```powershell
GameFreeze.exe --minimized   # Launch quietly in the system tray
GameFreeze.exe --status      # Print active game & frozen count (read-only)
GameFreeze.exe --freeze      # Toggle manual freeze via CLI
GameFreeze.exe --resume      # Resume all suspended processes safely
```

---

## Build & Test from Source

Requires **.NET 10 SDK** on Windows 10/11:

```powershell
git clone https://github.com/ravYOLO/GameFreeze.git
cd GameFreeze
dotnet test tests/GameFreeze.Tests/GameFreeze.Tests.csproj -c Release
dotnet publish src/GameFreeze.App/GameFreeze.App.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true
```

---

## Support & Contribute / Поддержать проект

If `GameFreeze` freed up FPS and RAM without killing your tabs, leave a **Star (⭐)** on GitHub! Ideas for presets, games, or improvements are always welcome in [**Issues**](https://github.com/ravYOLO/GameFreeze/issues).

Licensed under the [MIT License](./LICENSE).

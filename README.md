<div align="center">

# GameFreeze

**Smart, open-source Windows process suspender & FPS optimizer for gaming — freezes background bloat, throttles Discord/Spotify via EcoQoS, boosts game CPU & power plan, and resumes everything in <5 ms on `Alt+Tab`.**

**Умный открытый оптимизатор процессов для игр на Windows — усыпляет тяжёлый фон без закрытия вкладок, переводит связь/музыку в тихий EcoQoS, поднимает приоритет игры и схему питания, а при `Alt+Tab` мгновенно всё возвращает.**

[![Download](https://img.shields.io/badge/Download-v1.2.1-brightgreen?style=for-the-badge&logo=github)](https://github.com/ravYOLO/GameFreeze/releases/latest)
![Platform](https://img.shields.io/badge/OS-Windows%2010%20%2F%2011-0078D6?style=for-the-badge&logo=windows)
![Games](https://img.shields.io/badge/Games-200%2B%20Built--in-38BDF8?style=for-the-badge)
![Tech](https://img.shields.io/badge/.NET%2010-WPF%20%2B%20Win32-512BD4?style=for-the-badge)
[![Stars](https://img.shields.io/github/stars/ravYOLO/GameFreeze?style=for-the-badge&color=yellow)](https://github.com/ravYOLO/GameFreeze/stargazers)
![License](https://img.shields.io/badge/License-MIT-blue?style=for-the-badge)

</div>

---

## What's New in v1.2.1 / Что нового в v1.2.1

- **Real Non-Inflating RAM Savings Counter:** Tracks genuine live memory reduction (`Baseline - CurrentLiveWS`) per unique PID plus one-time closed bloat — never inflates infinitely across `Alt+Tab` switches or repeated RAM Clean clicks.
- **Upgraded Dark Menu & Progress Bars:** Vector sidebar icons, grouped sections, threat & active-process badges, full-dark dropdowns, and live progress bars on RAM and resource rows.
- **Installed App Disk Analyzer (`Вес приложений`):** Separate menu showing real disk footprint of installed programs & games (`Uninstall` registry + local app folders), live RAM badges if running, search/sorting, and 1-click folder / Windows uninstall links.
- **Basic Antivirus Threat Shield + Auto-Detect (`Антивирус-Щит`):** Heuristic background monitor checking Authenticode signatures (`WinVerifyTrust`), spoofed Windows binary names outside `C:\Windows`, double extensions (`.pdf.exe`), high-CPU unsigned processes in `Temp`/`AppData`, and risky startup entries — warns clearly (*"This may be malware!"*) with **Terminate**, **Quarantine (reversible)**, and **Trust** actions.
- **Includes All Core Optimizer Engines:** `<5 ms` Alt+Tab `SetWinEventHook`, `200+` recognized games, `EmptyWorkingSet`, EcoQoS Discord/Spotify throttling, Low Disk I/O & Page Priority (`NtSetInformationProcess`), temporary `1 ms` timer resolution, Game CPU priority, and High Performance power plan.

---

## Why GameFreeze vs "Game Boosters"?

| Feature | GameFreeze | Typical "Game Boosters" | Manual Task Killing |
| :--- | :---: | :---: | :---: |
| **Keeps browser tabs & sessions intact** | **Yes** | Kills apps | Loses tabs |
| **Keeps Discord/Spotify alive via EcoQoS** | **Yes** | No | Cuts voice/music |
| **Instant `<5 ms` Alt+Tab resume** | **Yes** | Laggy / polling | Manual reopen |
| **200+ auto-detected games** | **Yes** | Often paid | Manual |
| **Temporary Game CPU + Power Plan boost** | **Yes (reversible)** | Leaves tweaks behind | Manual |
| **Crash-proof PID+StartTime recovery** | **Yes** | No | No |
| **Zero ads, telemetry, or subscriptions** | **Yes (MIT)** | Adware/paid | N/A |

---

## Safety Guarantees / Гарантии безопасности

- **Anti-Cheat Safe:** GameFreeze **never injects DLLs** and **never modifies game memory or files**.
- **Sacred System Protection:** Windows core processes (`csrss`, `dwm`, `explorer`, `svchost`, `audiodg`), DPI bypasses (`winws`, `goodbyedpi`, `TgWsProxy_windows`), anti-cheats (`EasyAntiCheat`, `vgk`, `BEService`), launchers (`steam`, `epicgameslauncher`, `eadesktop`), and the active game are **hard-blocked from suspension/throttling**.
- **Atomic Crash Recovery (`%LocalAppData%\GameFreeze\frozen-state.json`):** Tracks `(PID, StartTimeUtcTicks, Name)`, original priorities, and previous Windows Power Scheme GUID so every optimization reverts safely even after a crash or OS shutdown.

---

## Quick Start / Быстрый старт

1. Download **`GameFreeze-win-x64-standalone.zip`** (portable, no runtime required) or **`GameFreeze-win-x64-light.zip`** (.NET 10 Desktop Runtime required) from [**Releases**](https://github.com/ravYOLO/GameFreeze/releases/latest).
2. Extract and launch `GameFreeze.exe`.
3. Launch any of the 200+ supported games (or add your own via **+ Pick Running App**), or press **`Ctrl + Shift + F12`** anytime.

### CLI Mode

```powershell
GameFreeze.exe --minimized   # Launch quietly in the system tray
GameFreeze.exe --status      # Print active game, boost state & frozen count (read-only)
GameFreeze.exe --freeze      # Toggle manual boost via CLI
GameFreeze.exe --resume      # Restore all suspended/throttled processes & power plan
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

If **GameFreeze** gave you smoother FPS without closing your tabs, leave a **Star (⭐)** on GitHub!

Licensed under the [MIT License](./LICENSE).

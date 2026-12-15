<h1 align="center">TrayWall-src</h1>

<p align="center"><img src="TrayWall_rollout.gif" width="800"></p>

<p align="center">Source code of TrayWall</p>

<p align="center"><a href="README.md">简体中文</a> | <b>English</b></p>

The program itself and the release packages live in [MSY-HQY/TrayWall](https://github.com/MSY-HQY/TrayWall).

This source is also packaged in this repository's releases: `TrayWall-src.zip` under [TrayWall 1.0.2 source](https://github.com/MSY-HQY/TrayWall-src/releases/tag/v1.0.2).

TrayWall is a small tool that lives in the system tray and does three things in one program: rotates static wallpapers on an interval, plays live wallpapers (video), and changes the taskbar's look (opaque, transparent, acrylic).

<h2 align="center">Download</h2>

- Installer (GitHub): https://github.com/MSY-HQY/TrayWall/releases/download/v1.0.2/TrayWall_1.0.2_Setup.exe
  (You can also find it under **Releases** in that repository's sidebar. Note that the green Code → Download ZIP there gives you the docs and screenshots, not the installer.)
- Quark drive: https://pan.quark.cn/s/241268d8fc0d
- Baidu drive: https://pan.baidu.com/s/1fek4lFHaBlT1gpt6H8IN6Q?pwd=Tray (code: `Tray`)

The drives hold one folder per version and new builds get added to it, so these links stay valid. Open an issue if one stops working.

<h2 align="center">Layout</h2>

| Path | What it is |
|---|---|
| `src/` | C# source of the main program `TrayWall.exe` and the renderer `TrayWall.Player.exe` |
| `tap/` | The injected component used for taskbar styling: `twtap.cpp` (DLL), `twinject.cpp` (injection host) |
| `assets/icon.ico` | Program icon |
| `build.bat` | Builds the main program and the renderer in one go |
| `references/` | Notes kept while developing |

<h2 align="center">Building</h2>

The main program and the renderer only need `csc.exe` that ships with .NET Framework:

```
cd <the directory you cloned>
build.bat
```

The output goes to `out\`. **Put `libmpv-2.dll` in `vendor\mpv\` before building** — the renderer plays video through it, and at 102.9 MB it is not kept in the repository. `build.bat` copies it next to the output.

You can take `libmpv-2.dll` out of a release package (the installer or the portable zip); it sits on the same level as `TrayWall.exe`.

The injected component needs Visual Studio's C++ toolchain (BuildTools is enough):

```
cd tap
build.bat
```

The SDK path inside `tap\build.bat` is written for 10.0.26100.0; if you have a different version installed, change that one line.

<h2 align="center">Runtime dependencies</h2>

- `libmpv-2.dll` (LGPL, dynamically linked)
- .NET Framework 4.x

<h2 align="center">Known issue</h2>

- The table inside the injected component (`g_entries` in `tap/twtap.cpp`) has no lock: the visual-tree callback thread adds and removes entries while the 500 ms timer thread walks it, and if the two collide the table can be corrupted — and what crashes is explorer.exe (your whole desktop and taskbar). This is planned as its own round and stays untouched until then: that code runs inside explorer, so a wrong fix crashes the desktop.

<h2 align="center">Why we built it</h2>

Because commercial wallpaper apps drag along a huge bundled ecosystem, with junk running in the background — and because Windows' own wallpaper rotation is so poor.

<h2 align="center">Credits</h2>

- **HQY-MSY** (HaiQinYan) — co-creator.

<h2 align="center">License</h2>

Copyright © 2026 **MSY-HQY** (MarkSimon) and **HQY-MSY** (HaiQinYan).

GPL-3.0, see [LICENSE](LICENSE).

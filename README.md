<h1 align="center">TrayWall-src</h1>

<p align="center">TrayWall 的源码</p>

程序本体和发行包在 [MSY-HQY/TrayWall](https://github.com/MSY-HQY/TrayWall)。

TrayWall 是一个常驻系统托盘的小工具，三件事合在一个程序里：按间隔轮播静态壁纸、播放动态壁纸（视频）、改变任务栏外观（不透明、透明、亚克力）。

## 目录

| 路径 | 是什么 |
|---|---|
| `src/` | 主程序 `TrayWall.exe` 和渲染进程 `TrayWall.Player.exe` 的 C# 源码 |
| `tap/` | 任务栏外观用的注入件：`twtap.cpp`（DLL）、`twinject.cpp`（注入宿主） |
| `assets/icon.ico` | 程序图标 |
| `build.bat` | 一键编译主程序和渲染进程 |
| `references/` | 开发时记的笔记 |

## 编译

主程序和渲染进程只需要 .NET Framework 自带的 `csc.exe`：

```
cd D:\projects\TrayWall
build.bat
```

产物在 `out\`。**编译前要把 `libmpv-2.dll` 放到 `vendor\mpv\`**——渲染进程靠它播视频，这个文件有 100 MB，不进仓库。`build.bat` 会把它拷到 `out\` 旁边。

注入件要用 Visual Studio 的 C++ 工具链（BuildTools 就行）：

```
cd tap
build.bat
```

`tap\build.bat` 里的 SDK 路径按 10.0.26100.0 写的，装了别的版本要自己改一行。

## 运行时依赖

- `libmpv-2.dll`（LGPL，动态链接）
- .NET Framework 4.x

## 致谢

- **HQY-MSY**（HaiQinYan）——共创作者。

## 许可

GPL-3.0，见 [LICENSE](LICENSE)。

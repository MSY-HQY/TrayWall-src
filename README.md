<h1 align="center">TrayWall-src</h1>

<p align="center"><img src="TrayWall_rollout.gif" width="800"></p>

<p align="center">TrayWall 的源码</p>

<p align="center"><b>简体中文</b> | <a href="README_EN.md">English</a></p>

程序本体和发行包在 [MSY-HQY/TrayWall](https://github.com/MSY-HQY/TrayWall)。

这份源码也打包放在本仓库的发行版里：[TrayWall 1.0.2 源码](https://github.com/MSY-HQY/TrayWall-src/releases/tag/v1.0.2) 的 `TrayWall-src.zip`。

TrayWall 是一个常驻系统托盘的小工具，三件事合在一个程序里：按间隔轮播静态壁纸、播放动态壁纸（视频）、改变任务栏外观（不透明、透明、亚克力）。

<h2 align="center">下载</h2>

- 安装包（GitHub）：https://github.com/MSY-HQY/TrayWall/releases/download/v1.0.2/TrayWall_1.0.2_Setup.exe
  （该仓库首页右边栏点 **Releases** 也能找到；点绿色 Code → Download ZIP 下载的是仓库里的文档和截图，不含安装包）
- 夸克网盘：https://pan.quark.cn/s/241268d8fc0d
- 百度网盘：https://pan.baidu.com/s/1fek4lFHaBlT1gpt6H8IN6Q?pwd=Tray （提取码：`Tray`）

网盘里是按版本放的文件夹，以后更新会直接往里加新包，这两个链接不用换。链接失效请提 issue。

<h2 align="center">目录</h2>

| 路径 | 是什么 |
|---|---|
| `src/` | 主程序 `TrayWall.exe` 和渲染进程 `TrayWall.Player.exe` 的 C# 源码 |
| `tap/` | 任务栏外观用的注入件：`twtap.cpp`（DLL）、`twinject.cpp`（注入宿主） |
| `assets/icon.ico` | 程序图标 |
| `build.bat` | 一键编译主程序和渲染进程 |
| `references/` | 开发时记的笔记 |

<h2 align="center">编译</h2>

主程序和渲染进程只需要 .NET Framework 自带的 `csc.exe`：

```
cd <克隆下来的目录>
build.bat
```

产物在 `out\`。**编译前要把 `libmpv-2.dll` 放到 `vendor\mpv\`**——渲染进程靠它播视频，这个文件有 102.9 MB，不进仓库。`build.bat` 会把它拷到 `out\` 旁边。

`libmpv-2.dll` 从发行包（安装包或免安装 zip）里拷出来就行，它跟 `TrayWall.exe` 在同一层。

注入件要用 Visual Studio 的 C++ 工具链（BuildTools 就行）：

```
cd tap
build.bat
```

`tap\build.bat` 里的 SDK 路径按 10.0.26100.0 写的，装了别的版本要自己改一行。

<h2 align="center">运行时依赖</h2>

- `libmpv-2.dll`（LGPL，动态链接）
- .NET Framework 4.x

<h2 align="center">已知问题</h2>

- 注入件里那张表（`tap/twtap.cpp` 的 `g_entries`）没有加锁：视觉树回调线程在增删，500 毫秒的定时器线程在遍历，两边同时碰上可能把表搞坏，崩的是 explorer.exe（整个桌面和任务栏）。这一条计划单独一轮改，改之前不动它——这段代码跑在 explorer 里，改错了崩的是桌面。

<h2 align="center">开发初衷</h2>

因为商业化壁纸软件捆绑的生态太庞大、后台还有流氓捆绑，也因为 Windows 系统自带的壁纸轮播太糟糕。

<h2 align="center">致谢</h2>

- **HQY-MSY**（HaiQinYan）——共创作者。

<h2 align="center">许可</h2>

版权 © 2026 **MSY-HQY**（MarkSimon）与 **HQY-MSY**（HaiQinYan）共同所有。

GPL-3.0，见 [LICENSE](LICENSE)。

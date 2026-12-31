# 构建校园续连

| 目录 | 内容 |
| --- | --- |
| `macOS/` | SwiftUI / AppKit 界面、菜单栏、网络调度和原生 HTTP 传输 |
| `Windows/` | Windows Forms 界面、通知区域图标、网页认证和 NSIS 安装脚本 |
| `Shared/Art/` | 两个平台使用的应用图标、连接状态和菜单栏、托盘图标 |
| `tests/` | 模拟门户、认证状态机和 macOS 界面预览 |

## 图标

仓库已包含两个平台的成品素材。修改图标时编辑 `Shared/SourceArt/` 中的 SVG，然后在安装了 `rsvg-convert` 的 Mac 上运行 `python3 Shared/prepare_art.py`。脚本按每个目标尺寸渲染，使用系统 `iconutil` 生成 ICNS，并打包 Windows ICO。程序运行时无需安装图形工具。

## macOS

当前源码版本为 **1.0.13（构建 63）**。在装有 Xcode Command Line Tools 或完整 Xcode 的 Mac 上，从仓库根目录运行以下命令。构建脚本需要 Python 3.8 或更新版本。

```sh
python3 macOS/build.py
bash tests/check_mac.sh
bash tests/preview_mac.sh
```

构建脚本会生成 `build/mac/校园续连.app` 和 `release/CampusRelink-macOS.zip`。应用包含 arm64 和 x86_64 两个架构，最低系统为 macOS 13。默认使用临时签名，供本机开发验证。使用指定签名时，可传入 `--sign <identity>`。如果同步文件夹添加 Finder 属性导致签名校验失败，使用 `--app-parent` 指定本机非同步构建目录。用于公开分发的应用需要 Developer ID 签名、Hardened Runtime 和 Apple 公证。[Apple 公证说明](https://developer.apple.com/documentation/security/notarizing-macos-software-before-distribution)

`tests/check_mac.sh` 使用模拟账号、独立存储和注入请求检查认证、掉线恢复和唤醒等逻辑。

`tests/preview_mac.sh` 用内存中的模拟网络和空凭据检查菜单栏图标、渲染各状态和编辑表单，图片输出至 `build/ui-preview/screenshots/`。

## Windows

Windows 源码版本为 **1.0.13**。需要 Windows 10 或 11 和 .NET Framework 4.8 或更高版本。构建需要带 .NET Framework 4.8 Developer Pack 的 Visual Studio 或 MSBuild。打包需要 NSIS 3.x。

```powershell
msbuild Windows\LightLink.csproj -restore -p:Configuration=Release
$out = (Resolve-Path Windows\bin\Release\net48).Path
makensis /WX /INPUTCHARSET UTF8 "/DOUT_DIR=$out" Windows\Installer.nsi
```

安装器为 `CampusRelink-Windows-1.0.13-Setup.exe`，按当前用户安装。升级前从通知区域退出校园续连，再运行新版安装器。也可以用 `Windows/build.py` 交叉构建，运行 `python3 Windows/build.py --help` 查看工具链和输出目录选项。

Windows 认证夹具可通过 `python3 tests/check_windows.py <.NET 8 SDK 目录>` 运行。1.0.13 的离屏检查使用 `tests/UiChecks.cs` 作为独立入口，覆盖三个连接状态、长网络名、两个开关、自动滚动表单、删除和卸载入口。不要把测试入口编入分发包。在 Windows 验证环境中已静默安装本版，核对版本号、安装后文件与构建产物一致，并验证旧版快捷方式迁移。目标机器上的高 DPI 切换和真实校园网重新认证仍需现场验收。

# 构建银杏连

| 目录 | 内容 |
| --- | --- |
| `macOS/` | SwiftUI / AppKit 界面、菜单栏、网络调度和原生 HTTP 传输 |
| `Windows/` | Windows Forms 界面、通知区域图标、网页认证和 NSIS 安装脚本 |
| `Shared/Art/` | 两个平台使用的插画和图标 |
| `tests/` | 模拟门户、认证状态机和 macOS 界面预览 |

## macOS

当前源码版本为 **1.0.12（构建 62）**。在装有 Xcode Command Line Tools 或完整 Xcode 的 Mac 上，从仓库根目录运行以下命令。构建脚本需要 Python 3.8 或更新版本。

```sh
python3 macOS/build.py
bash tests/check_mac.sh
```

构建脚本会生成 `build/mac/银杏连.app` 和 `release/GinkgoLink-macOS.zip`。应用包含 arm64 和 x86_64 两个架构，最低系统为 macOS 13。默认使用临时签名，供本机开发验证。使用指定签名时，可传入 `--sign <identity>`。用于公开分发的应用需要 Developer ID 签名、Hardened Runtime 和 Apple 公证。[Apple 公证说明](https://developer.apple.com/documentation/security/notarizing-macos-software-before-distribution)

`tests/check_mac.sh` 使用模拟账号、独立存储和注入请求检查认证、掉线恢复和唤醒等逻辑。

## Windows

Windows 源码版本为 **1.0.12**。需要 Windows 10 或 11 和 .NET Framework 4.8 或更高版本。构建需要带 .NET Framework 4.8 Developer Pack 的 Visual Studio 或 MSBuild。打包需要 NSIS 3.x。

```powershell
msbuild Windows\LightLink.csproj -restore -p:Configuration=Release
$out = (Resolve-Path Windows\bin\Release\net48).Path
makensis /WX /INPUTCHARSET UTF8 "/DOUT_DIR=$out" Windows\Installer.nsi
```

安装器为 `GinkgoLink-Windows-1.0.12-Setup.exe`，按当前用户安装。升级前从通知区域退出银杏连，再运行新版安装器。也可以用 `Windows/build.py` 交叉构建，运行 `python3 Windows/build.py --help` 查看工具链和输出目录选项。

Windows 认证夹具可通过 `python3 tests/check_windows.py <.NET 8 SDK 目录>` 运行。1.0.12 的离屏检查覆盖三种连接状态、两个开关、直接删除和底部卸载入口，核对了放大字号及长提示下的文字显示。使用模拟配置的隔离安装验证了 1.0.10 到 1.0.12 的升级、默认取消和确认卸载，以及配置与 DPAPI 凭据的保留。真实校园网重新认证仍需在目标环境验收。

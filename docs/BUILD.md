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

当前 Windows 源码版本为 **1.0.2**。在 Windows 10 / 11 上，用装有 **.NET Framework 4.8 Developer Pack** 的 Visual Studio 或 MSBuild 构建。构建时保留同一仓库中的 `Shared/Art/`。

```powershell
msbuild Windows\LightLink.csproj -restore -p:Configuration=Release
```

可选用 NSIS 打包安装器。也可以用 `Windows/build.py` 交叉构建，运行 `python3 Windows/build.py --help` 查看工具链及安装器参数。Windows 安装和真实校园门户仍需在目标环境中验收。

<div align="center">

# 银杏连 · GinkgoLink

**让校园 Wi-Fi 的网页认证掉线后自动重连。**

[下载 macOS 预发布版](https://github.com/keithbuildlab/GinkgoLink/releases/tag/v1.0.12) · [下载 Windows 安装包](https://github.com/keithbuildlab/GinkgoLink/releases/download/v1.0.12/GinkgoLink-Windows-1.0.12-Setup.exe) · [构建说明](docs/BUILD.md) · [查看全部发行版](https://github.com/keithbuildlab/GinkgoLink/releases)

</div>

## 它做什么

先用系统加入校园 Wi-Fi，再在银杏连里保存一次**校园网网页认证**账号。开启「自动连接」后，银杏连会在后台检查连接，并在认证失效时尝试重新登录。macOS 从睡眠唤醒后也会重新检查。不替代系统 Wi-Fi 设置，不需要在银杏连里保存无线密码。

## 看一眼界面

| 未连接 | 质量较差 | 连接良好 |
| :---: | :---: | :---: |
| ![等待校园 Wi-Fi](docs/screenshots/macos-offline.png) | ![质量较差，示例延迟 380 毫秒](docs/screenshots/macos-weak.png) | ![连接良好，示例延迟 70 毫秒](docs/screenshots/macos-good.png) |

上图是 macOS 版的模拟状态。菜单栏用空心、琥珀色实心和绿色实心银杏图标对应这三种状态。

## 安装

| 平台 | 获取方式 |
| --- | --- |
| **macOS 13 或更新版本** · Apple Silicon / Intel | 下载 [macOS 1.0.12](https://github.com/keithbuildlab/GinkgoLink/releases/tag/v1.0.12)，打开 `GinkgoLink-macOS-1.0.12.dmg`，把「银杏连」拖入「应用程序」后打开。 |
| **Windows 10 / 11** · .NET Framework 4.8 或更新版本 | 下载并运行 [Windows 1.0.12 安装包](https://github.com/keithbuildlab/GinkgoLink/releases/download/v1.0.12/GinkgoLink-Windows-1.0.12-Setup.exe)。安装仅针对当前用户，无需管理员权限。升级前请从通知区域退出银杏连。 |

> macOS 安装包为私有预发布，使用 Apple Development 签名，尚未通过 Apple 公证。在其他 Mac 上首次运行可能被 Gatekeeper 拦截。[Apple 分发说明](https://developer.apple.com/macos/distribution/)
>
> Windows 安装包尚未做 Authenticode 签名。

## 三步开始

1. **连接 Wi-Fi。** 从系统 Wi-Fi 菜单加入学校网络；无线密码也在系统界面输入。
2. **保存网页登录。** 打开银杏连，点右上角「＋」→「识别登录页」。如未自动识别，输入学校提供的登录地址再试，随后填写网页认证账号、密码，点「保存并连接」。
3. **开启自动连接。** 想每次登录系统后自动运行，再打开「登录时启动」。关窗后应用会在后台运行。macOS 可从 Dock 或菜单栏重新打开，Windows 可从通知区域重新打开。需要退出时，macOS 用菜单栏菜单，Windows 用通知区域菜单。

## 常见问题

- **换账号或删配置：** 从「＋」打开编辑页。若保存过多个校园网，先选中要编辑的网络。macOS 点「删除」会立即移除该网络的配置及钥匙串凭据。
- **Mac 上识别不到 Wi-Fi：** 从「＋」点「允许识别 Wi-Fi」，按系统提示授予位置权限。若系统要求访问本地网络或批准登录项，在系统设置中为银杏连开启对应权限。
- **登录页无法自动处理：** 支持 Dr.COM 和可识别的标准表单。验证码、短信或复杂脚本请在浏览器手动处理。若 VPN 拦截校园网认证地址，可在 VPN 中为该地址设直连。
- **Mac 上卸载：** 首页底部点「卸载银杏连…」→「移到废纸篓」。这会取消登录时启动并退出，但保留校园网配置和登录信息。若要一并清除，请在卸载前从「＋」删除对应网络。
- **Windows 上卸载：** 从首页底部点「卸载银杏连…」，也可在 Windows 设置的应用列表中卸载。卸载会保留校园网配置和登录信息，并取消登录时启动。

## 隐私

只有已保存的校园 Wi-Fi 才会触发后台认证。登录凭据保存在本机，macOS 使用系统钥匙串，Windows 使用当前用户的 DPAPI。外网连通性通过单独的 HTTPS 请求检查。

## Star 趋势

[![银杏连 GitHub Star 趋势](docs/star-history.svg)](https://github.com/keithbuildlab/GinkgoLink/stargazers)

图表使用 GitHub 的仓库 Star 总数，按北京时间记录，未使用第三方图表服务。

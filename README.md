<div align="center">

<img src="Shared/Art/mark.png" alt="" width="76">

# 校园续连 · CampusRelink

**校园 Wi-Fi 还连着，网页却又要求登录？**

校园续连会在后台检查已保存网络的网页认证状态，失效后自动尝试重新登录。主要面向中国科学院金属研究所新大厦。

**[下载 Mac 版](https://github.com/wqtscu/CampusRelink/releases/download/v1.0.13/CampusRelink-macOS-1.0.13.dmg)**　·　**[下载 Windows 版](https://github.com/wqtscu/CampusRelink/releases/download/v1.0.13/CampusRelink-Windows-1.0.13-Setup.exe)**

[安装与排错](docs/GUIDE.md)　·　[版本与校验值](https://github.com/wqtscu/CampusRelink/releases/tag/v1.0.13)　·　[从源码构建](docs/BUILD.md)

</div>

## 适用网络

如果你在金属所新大厦连上 Wi-Fi 后还需要在浏览器输入账号和密码，按下方步骤设置一次即可。无线密码由系统管理。

其他楼宇或学校的网络也可以尝试识别，但兼容性取决于登录页。校园续连支持部分 Dr.COM 门户和标准网页表单。遇到短信、验证码、扫码或复杂脚本，请在浏览器中完成认证。

## 安装 1.0.13 预发布版

| 系统 | 下载后怎么做 |
| --- | --- |
| [macOS 13 及以上](https://github.com/wqtscu/CampusRelink/releases/download/v1.0.13/CampusRelink-macOS-1.0.13.dmg) · Apple Silicon / Intel | 打开 DMG，把「校园续连」拖到「应用程序」。推出磁盘映像，从「应用程序」打开校园续连。 |
| [Windows 10 / 11](https://github.com/wqtscu/CampusRelink/releases/download/v1.0.13/CampusRelink-Windows-1.0.13-Setup.exe) · .NET Framework 4.8 或更高版本 | 运行 Setup.exe，完成后从开始菜单打开「校园续连」。仅为当前用户安装，无需管理员权限。 |

> Mac 版使用 Apple Development 签名，尚未公证。Windows 安装包尚未签名。系统可能阻止首次打开。安装前请[核对下载文件并了解系统提示](docs/GUIDE.md#安装前检查)。升级前请从菜单栏或通知区域退出旧版。Mac 用户请留意[改名后的升级步骤](docs/GUIDE.md#在-mac-上安装)，避免新旧两份应用同时运行。

## 第一次连接

1. **加入校园 Wi-Fi**。在系统中连接金属所新大厦的校园 Wi-Fi，再打开校园续连。如果应用提示「允许识别 Wi-Fi」，按提示授予位置权限。
2. **点右上角的「＋」**。先把登录地址留空，点「识别登录页」。识别失败时，填入所里公布的网页认证地址再试。
3. **核对登录站点**。确认无误后填写网页认证账号和密码，按页面要求选择运营商等选项，点「保存并连接」。
4. **查看首页**。保存会开启「自动连接」，首次添加时也会尝试开启「登录时启动」。按需调整两个开关，打开常用网页确认可以上网。关闭窗口后应用仍在后台运行。

## 看懂连接状态

| 未连接 | 质量较差 | 连接良好 |
| :---: | :---: | :---: |
| ![灰色斜杠，等待校园 Wi-Fi](docs/screenshots/macos-offline.png) | ![琥珀色感叹号，示例延迟 380 毫秒](docs/screenshots/macos-weak.png) | ![蓝色信号和对勾，示例延迟 70 毫秒](docs/screenshots/macos-good.png) |
| 查看提示，检查 Wi-Fi 和登录信息 | 可能仍能上网，先试着打开网页 | 两次外网检测都在 250 毫秒内成功 |

上图来自 macOS 模拟网络。菜单栏和 Windows 通知区域用带斜杠、感叹号或对勾的环形箭头表示这三种状态。

[Windows 首页](docs/screenshots/windows-good.png) · [Mac 登录表单](docs/screenshots/macos-editor.png) · [Windows 登录表单](docs/screenshots/windows-editor.png)

## 日常使用

- **重新打开或退出**　Mac 点 Dock 或菜单栏的环形箭头，Windows 点任务栏通知区域的图标。要完全停止运行，在图标菜单中选「退出校园续连」。
- **改密码或换账号**　点「＋」，选中对应校园网，修改后点「保存并连接」。临时停用可直接关闭「自动连接」。
- **卸载**　首页底部点「卸载校园续连…」。默认保留登录信息。如需清除，请先在「＋」中逐个选中网络并点「删除」，点下即生效。
- **遇到问题**　查看[权限、认证失败和外网不可达的解决办法](docs/GUIDE.md#常见问题)。[提交问题](https://github.com/wqtscu/CampusRelink/issues)时请隐去账号、网络名称、登录地址和页面内容。

只有已保存且匹配的 Wi-Fi 才会触发后台认证。Mac 用系统钥匙串保存凭据，Windows 用当前用户的 DPAPI 保护凭据。[了解网络请求和数据保留方式](docs/GUIDE.md#隐私与卸载)

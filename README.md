# DualChatGPT

让两个 ChatGPT 账号在 macOS 上同时在线，各自使用 Codex。

[English](README_EN.md) · [快速开始](#快速开始) · [图标主题](#图标主题) · [数据管理](#数据管理)

## 快速开始

管理器需要 macOS 14 或更高版本。请先将官方 `ChatGPT.app` 安装到 `/Applications`。从源码构建还需要 Xcode 命令行工具。

```bash
git clone https://github.com/MaiwulanjiangMaiming/DualChatGPT.git
cd DualChatGPT
./manager/build.sh
```

在 Finder 的 `~/Applications` 中双击 **DualChatGPT Manager**，点击「安装副本」。完成后分别在原版和副本中登录。

管理器打开时会检测本机的官方应用版本。官方应用更新后，在管理器里点击「更新副本」即可。

命令行安装可运行 `./setup.sh`，更新副本可运行 `./setup.sh --update`。查看可用选项请运行 `./setup.sh --help`。

## 图标主题

![DualChatGPT 的十款图标主题](preview.png)

在「图标主题」选一款配色，也可以导入正方形 PNG 或 ICNS，或恢复原版图标。应用图标后，管理器会按需重启副本。

## 数据管理

副本将 Codex 和桌面数据存放在 `~/Library/Application Support/DualCodex`。管理器可按需同步本地项目、已连接主机上的远程项目和分类。

「数据与卸载」提供备份、恢复和卸载。卸载会将副本移到废纸篓，保留本地数据供重新安装时使用。管理器在本机读取并复制官方应用，仓库只提供工具源码和主题素材。

## 授权

部分主题基于 William Ryan 的素材。授权见 [icons/LICENSE](icons/LICENSE)。

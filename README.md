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

## 可选代理设置

如果展开或折叠侧栏分组时出现 `Failed to update section`，且你的网络需要代理才能连接 ChatGPT，可以为副本单独配置 HTTPS 代理。

1. 在 Finder 按 `⌘⇧G`，前往 `~/Library/Application Support/DualCodex/`。
2. 在该目录创建纯文本文件 `https-proxy`，文件名不带 `.txt`。只写一行代理地址，例如 `http://127.0.0.1:8080`。请按自己的代理软件设置填写协议、主机和端口。使用本机代理时，请先启动代理软件。
3. 按 `⌘Q` 完全退出 DualChatGPT，再从 Dock 打开。修改地址后同样需要重启副本。

清空或删除该文件后重启，副本会沿用原有环境设置。此配置只影响 DualChatGPT 及其继承环境的子进程，不会修改系统代理或官方 ChatGPT。请勿在文件里保存密码。

## 授权

部分主题基于 William Ryan 的素材。授权见 [icons/LICENSE](icons/LICENSE)。

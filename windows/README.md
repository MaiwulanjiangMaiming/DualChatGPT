# DualChatGPT for Windows

[English](README_EN.md) · [项目主页](../README.md) · [下载发布包](https://github.com/MaiwulanjiangMaiming/DualChatGPT/releases)

在 Releases 选择 `DualChatGPT-Windows-v*.zip`，核对同名 `.sha256` 文件中的校验值并完整解压。GitHub 自动生成的源码包需要自行编译。此工具由社区开发，界面为简体中文。Windows 预览版尚未进行代码签名，发布包不包含官方客户端。

主号从官方 ChatGPT 打开，副号使用单独的桌面配置和 Codex 目录。请先在当前 Windows 用户下安装并打开一次带 Codex 的 Microsoft Store 版 ChatGPT（`OpenAI.Codex`）。日常使用无需管理员权限。

## 第一次打开

1. 双击 `DualChatGPT Manager.exe`，管理器会显示本机版本和副号运行状态。
2. 保留同目录的 `DualChatGPT.exe` 即可直接使用便携模式。也可以点 **安装副号入口**，将管理器内置的启动器安装到当前用户的开始菜单。
3. 在 **图标主题** 选择图标，点击 **保存并应用**，再点右上角的 **打开副号**。在新窗口登录另一个账号。若浏览器自动选了主号，请先切换账号再授权。

以后可从开始菜单或便携启动器直接打开副号。两个入口使用同一套副号数据。主号可以保持运行。

## 安装与更新

管理器打开时、重新激活时和每 30 秒检查本机官方应用版本，也可点击 **检查更新**。**上次安装对应版本** 指上次部署启动器时检测到的官方版本。官方客户端由 Microsoft Store 更新，主副号共用程序文件。

**更新副号入口** 和 **重新安装** 会校验并重新部署启动器与快捷方式，保留主题和账号数据。如果已有同名文件且无法确认归属，管理器会停止操作并保留该文件。更新、重装和卸载前请完全退出副号。

## 图标主题

从[十款主题](../preview.png)中挑选图标，用 **选择颜色** 调色，或切回 **原版图标**。也可导入正方形的 PNG、ICO 和包含 PNG 图层的 ICNS。边长须为 16–4096 像素，文件不超过 16 MB。导入图片保留自身边距。**沿用当前** 可撤销预览，**恢复默认** 会选中青绿。

点 **保存并应用** 后，运行中的副号通常会在一两秒内刷新任务栏图标，无需重启。关闭管理器后，图标助手仍会运行到副号完全退出。更改只应用到运行中的副号窗口，官方应用、托盘、EXE 和已固定的快捷方式保留各自图标。切换主题时 Windows 任务栏可能重新排列图标。

## 项目同步

1. 主号先在 Codex 中打开或创建项目。副号也要登录 Codex 并打开或创建一个项目，生成本机项目数据库。同步分类前，副号需先创建一个分类。同步远程项目时，副号需先添加并连接相应主机。
2. 保存工作并完全退出副号。关闭窗口后若仍在托盘运行，请从托盘退出副号，直到管理器显示 **副号已退出**。
3. 进入 **项目同步** 查看主号侧栏。可逐项勾选、按组全选、全部选中或清空。刷新会保留仍然存在的选项。点击 **同步所选** 并确认后，管理器先备份副号，再合并项目入口、排序、外观、已有远程对话的关联和分类。重新打开副号即可查看。

主号数据库以只读方式打开。已存在的项目会按路径匹配，分类只关联副号已有或此次选中的项目。不可访问的本地路径、未连接的远程主机会跳过。同步不复制项目文件、远程凭据、登录信息或对话正文。主副号可能编辑同一目录中的文件，请留意冲突。

管理器针对当前 Windows 版 Codex 的 `.codex-global-state.sqlite` 和 `state_5.sqlite` 结构实现。数据库尚未初始化、结构不兼容、存在多个无法区分的分类作用域或链接文件时，操作会停止。请勿手动创建空数据库或直接复制主号数据库。

## 数据与卸载

- **创建备份** 会复制副号数据目录，包括本地登录信息、Codex 历史、桌面设置和缓存。工作区源文件和单独保存的图标主题不属于这份备份。
- **查看数据** 和 **查看备份** 会打开对应目录。备份未加密，可能占用较多空间。请勿上传、分享或随意修改备份内容。
- **恢复** 会先校验所选备份，在当前数据存在时再创建一份安全备份，然后替换副号目录。若替换失败，程序会尝试回滚。请预留足够磁盘空间。
- **卸载入口** 仅移除管理器安装的启动器、快捷方式和安装记录。官方应用、便携版、管理器、副号数据、主题及备份均保留。

同步、备份、恢复和卸载期间请保持副号完全退出。若有程序占用副号文件，请先保存工作并关闭相关程序。

| 目录 | 内容 |
| --- | --- |
| `%USERPROFILE%\.dualchatgpt\codex` | 副号 Codex 数据（`CODEX_HOME`） |
| `%USERPROFILE%\.dualchatgpt\desktop` | 副号桌面数据（`CODEX_ELECTRON_USER_DATA_PATH` 和 `--user-data-dir`） |
| `%LOCALAPPDATA%\Programs\DualChatGPT` | 可选安装的启动器与安装记录 |
| `%LOCALAPPDATA%\DualLaunchers\DualChatGPT` | 主题、图标和图标助手的进程记录 |
| `%LOCALAPPDATA%\DualLaunchers\DualChatGPT\Backups` | 本机副号备份 |

## 检查与构建

使用 Windows PowerShell 5.1 和 .NET Framework 4.8。从 Git 克隆的仓库根目录运行以下命令。构建和测试与 macOS 共用根目录下的 [icons](../icons/) 主题。

```powershell
Set-Location windows
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\build.ps1
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\test.ps1
```

测试在临时目录验证安装与卸载、图标切换、项目合并、备份与回滚，并用模拟项目检查四个页面。给测试脚本加上 `-CheckInstalled` 可查看本机应用路径和图标助手状态，不会启动 ChatGPT。加上 `-PreviewDirectory .\previews` 可导出四个页面的离线预览。

要验证图标，保持副号窗口和主屏任务栏可见，运行 `powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\tools\verify-taskbar.ps1`。脚本在内存中比对图标位置和颜色，不保存屏幕图像。图案重复、透明或被遮挡时，结果可能不准确。

重新编译前请关闭管理器。要在不替换当前版本的情况下编译，可给构建脚本传入 `-OutputDirectory .\build`。以下命令让图标助手还原窗口属性并退出，保留客户端运行，再用系统自带的 .NET Framework 编译器重建两个 EXE 和图标。最后一条仅连接当前会话中仍在运行的副号，可按需执行。

```powershell
.\DualChatGPT.exe --restore | Out-String
Start-Sleep -Seconds 2
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\build.ps1
.\DualChatGPT.exe --resume
```

## 发布便携包

首次构建后，在本目录运行 `powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\package.ps1`。脚本会先执行测试，再把两个 EXE、中英文使用说明和图标许可打包到 `dist`，并生成独立的 SHA-256 校验文件。打包不会上传文件。

部分主题基于 William Ryan 的素材。授权见 [icons/LICENSE](../icons/LICENSE)。

# DualChatGPT for Windows

[简体中文](README.md) · [Project home](../README_EN.md) · [Releases](https://github.com/MaiwulanjiangMaiming/DualChatGPT/releases)

Run a second ChatGPT account with separate desktop and Codex data. The manager UI is in Simplified Chinese. This community project has been tested on Windows 11.

## Get started

1. Install and open the official Microsoft Store ChatGPT desktop app with Codex. Keep using it for your primary account.
2. On the Releases page, choose `DualChatGPT-Windows-v*.zip`, extract all files to a dedicated folder and open `DualChatGPT Manager.exe`. Builds are unsigned. Check the ZIP against the SHA-256 digest provided with the release.
3. Click **打开副号** and sign in to the second account. Keep the two executables together for portable use. You can also add a per-user Start menu shortcut with **安装副号入口**.

## Manager tabs

| Tab | What it does |
| --- | --- |
| 安装与更新 | Checks the local app version, installs and updates the secondary launcher. Microsoft Store updates the official client. |
| 图标主题 | Choose one of ten themes, tint it, restore the original icon or import a square PNG, ICO or PNG-based ICNS. Select **保存并应用** to update the running window. Pinned shortcuts retain their own icons. |
| 项目同步 | Select local projects, connected remote projects or sidebar categories to merge into the second profile. It makes a backup first. |
| 数据与卸载 | Back up, restore, open local folders or remove the installed launcher. Uninstalling leaves portable files, account data, themes and backups in place. |

Before syncing, open or create a Codex project in each account. For categories, create a category in the second account first. Connect the corresponding remote hosts before syncing remote projects. Fully quit the second account before syncing, backing up, restoring, updating or uninstalling the launcher. The primary account can stay open.

Sync reads the primary sidebar and merges metadata. It does not copy sign-in credentials, project source files or conversation text. The two accounts still share the same Windows user and can edit the same files. Sync depends on the installed Codex database schema and stops if the format is unsupported.

The secondary profile is in `%USERPROFILE%\.dualchatgpt`. Themes and backups are under `%LOCALAPPDATA%\DualLaunchers\DualChatGPT`. Keep backups private. They are unencrypted and include sign-in data, Codex history and desktop settings. Restoring creates a safety backup of existing data first.

## Build and test

Use Windows PowerShell 5.1 and .NET Framework 4.8. Run these commands from the root of your Git checkout. The build shares the theme PNGs in [icons](../icons/).

```powershell
Set-Location windows
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\build.ps1
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\test.ps1
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\package.ps1
```

The last step tests and packages the local build in `dist` with a separate SHA-256 checksum. No files are published. Some themes are based on artwork by William Ryan. See [icons/LICENSE](../icons/LICENSE).

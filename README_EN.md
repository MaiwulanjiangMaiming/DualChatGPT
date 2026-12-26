# DualChatGPT

Use two ChatGPT accounts side by side on macOS or Windows, with separate sign-ins and Codex data.

[简体中文](README.md) · [Quick start](#quick-start) · [Icon themes](#icon-themes) · [Data management](#data-management)

## Quick start

| Platform | Get started |
| --- | --- |
| Windows | [Download the portable ZIP](https://github.com/MaiwulanjiangMaiming/DualChatGPT/releases/download/windows-v3.0.0/DualChatGPT-Windows-v3.0.0.zip) · [Windows guide](windows/README_EN.md) |
| macOS | [Build from source](#macos-setup) · [Icon themes](#icon-themes) |

On **Windows**, install and open the official ChatGPT desktop app with Codex from the Microsoft Store. Extract the entire ZIP, open `DualChatGPT Manager.exe` and select **打开副号** to sign in to your second account. The Windows interface is in Simplified Chinese.

This community project requires the official app on each platform. The Windows preview is unsigned. Check the ZIP against the SHA-256 digest in the [release notes](https://github.com/MaiwulanjiangMaiming/DualChatGPT/releases/tag/windows-v3.0.0).

## macOS setup

The manager requires macOS 14 or later and the official `ChatGPT.app` in `/Applications`. Building from source also requires the Xcode Command Line Tools.

```bash
git clone https://github.com/MaiwulanjiangMaiming/DualChatGPT.git
cd DualChatGPT
./manager/build.sh
```

Open **DualChatGPT Manager** from `~/Applications` in Finder. Use the install section to create the copy, then sign in to each app.

The manager checks the locally installed version of the official app while its window is open. Use the update button after updating the official app.

Run `./setup.sh` to install or `./setup.sh --update` to update your copy. Run `./setup.sh --help` for options.

## Icon themes

![Ten DualChatGPT icon themes](preview.png)

Choose a theme, import a square image or restore the official artwork.

- **Windows** supports PNG, ICO and ICNS files with PNG frames. Select **保存并应用** to update the second account’s taskbar icon while it’s running.
- **macOS** supports PNG and ICNS files. The manager restarts the copy when needed.

## Data management

Use project sync to merge selected local projects, remote projects on connected hosts and sidebar categories into the second account. Project files stay in their original locations.

The data section offers backup and restore. Keep backups private because they contain sign-in data. Uninstalling keeps your local data.

- **Windows** stores the second profile in `%USERPROFILE%\.dualchatgpt`. Both accounts use the same official app. Uninstalling removes only the installed launcher and its shortcut and installation record.
- **macOS** stores the second profile in `~/Library/Application Support/DualCodex`. The manager copies the official app locally and moves that copy to the Trash on uninstall.

## Optional proxy settings

On **macOS**, if expanding or collapsing a sidebar section shows `Failed to update section` and your network requires a proxy to reach ChatGPT, you can configure an HTTPS proxy for the copy.

1. In Finder, press `⌘⇧G` and go to `~/Library/Application Support/DualCodex/`.
2. Create a plain text file named `https-proxy` without a `.txt` extension. Enter one proxy URL on a single line, for example `http://127.0.0.1:8080`. Use the protocol, host and port from your own proxy settings. If you use a local proxy, start it first.
3. Quit DualChatGPT with `⌘Q` and reopen it from the Dock. Restart the copy after each change.

To restore the inherited network settings, empty or delete the file and restart the copy. The setting applies only to DualChatGPT and child processes that inherit its environment. It leaves the system proxy and official ChatGPT app unchanged. Keep passwords out of this file.

## Licensing

Some themes are based on artwork by William Ryan. See [icons/LICENSE](icons/LICENSE) for the license.

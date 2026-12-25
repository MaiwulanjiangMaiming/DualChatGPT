# DualChatGPT

Run two ChatGPT accounts side by side on macOS, each with its own Codex workspace.

[简体中文](README.md) · [Quick start](#quick-start) · [Icon themes](#icon-themes) · [Data management](#data-management)

## Quick start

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

Use the icon section to choose a theme, import a square PNG or ICNS file, or restore the official artwork. The manager restarts the copy when needed.

## Data management

The copy stores its Codex and desktop data under `~/Library/Application Support/DualCodex`. The manager can sync selected local projects, remote projects on connected hosts, and sidebar categories.

The data section offers backup, restore, and uninstall. Uninstall moves the copy to the Trash and keeps its local data for reinstallation. The manager copies the official app locally. The repository contains the tool source and theme assets.

## Optional proxy settings

If expanding or collapsing a sidebar section shows `Failed to update section` and your network requires a proxy to reach ChatGPT, you can configure an HTTPS proxy for the copy.

1. In Finder, press `⌘⇧G` and go to `~/Library/Application Support/DualCodex/`.
2. Create a plain text file named `https-proxy` without a `.txt` extension. Enter one proxy URL on a single line, for example `http://127.0.0.1:8080`. Use the protocol, host and port from your own proxy settings. If you use a local proxy, start it first.
3. Quit DualChatGPT with `⌘Q` and reopen it from the Dock. Restart the copy after each change.

To restore the inherited network settings, empty or delete the file and restart the copy. The setting applies only to DualChatGPT and child processes that inherit its environment. It leaves the system proxy and official ChatGPT app unchanged. Keep passwords out of this file.

## Licensing

Some themes are based on artwork by William Ryan. See [icons/LICENSE](icons/LICENSE) for the license.

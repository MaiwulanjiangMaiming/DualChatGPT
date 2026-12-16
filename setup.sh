#!/bin/bash
set -euo pipefail
umask 077

source_app="/Applications/ChatGPT.app"
target_app="$HOME/Applications/DualChatGPT.app"
profile="$HOME/Library/Application Support/DualCodex"
source_dir="$(cd -- "$(dirname -- "$0")" && pwd -P)"
icon=""

update=0
usage() {
    echo "用法: ./setup.sh [--update] [--scheme teal|blue|purple|yellow|white|rose|mint|orange|indigo|red | --icon 路径 | --original]"
    echo "      ./setup.sh --check"
}

while (( $# )); do
    case "$1" in
        --help) usage; exit 0 ;;
        --check)
            for item in "$source_app" "$target_app"; do
                if [[ -d "$item" ]]; then
                    echo "$item  $(plutil -extract CFBundleShortVersionString raw "$item/Contents/Info.plist")"
                else
                    echo "$item  未安装"
                fi
            done
            exit 0 ;;
        --update) update=1 ;;
        --original) icon=original ;;
        --scheme)
            case "${2:-}" in
                teal|blue|purple|yellow|white|rose|mint|orange|indigo|red) icon="$source_dir/icons/$2.png" ;;
                *) usage >&2; exit 2 ;;
            esac
            shift ;;
        --icon)
            [[ -f "${2:-}" ]] || { usage >&2; exit 2; }
            icon="$(realpath "$2")"
            shift ;;
        *) usage >&2; exit 2 ;;
    esac
    shift
done

if [[ -e "$target_app" || -L "$target_app" ]]; then
    if [[ "$update" != 1 || -L "$target_app" ||
          "$(plutil -extract CFBundleIdentifier raw "$target_app/Contents/Info.plist")" != local.dualcodex.side ]]; then
        echo "目标已存在。更新现有 DualChatGPT 请用 --update。" >&2
        exit 1
    fi
    previous="$(stat -f %i "$target_app")"
    if [[ -z "$icon" && -f "$target_app/Contents/Resources/DualCodex.icns" ]]; then
        icon="$target_app/Contents/Resources/DualCodex.icns"
    fi
elif [[ -z "$icon" ]]; then
    icon="$source_dir/icons/teal.png"
fi
if [[ "$(plutil -extract CFBundleIdentifier raw "$source_app/Contents/Info.plist")" != "com.openai.codex" ||
      ! -x "$source_app/Contents/MacOS/ChatGPT" ]]; then
    printf 'Could not find the official Codex at %s\n' "$source_app" >&2
    exit 1
fi

mkdir -p "$HOME/Applications"
staging="$(mktemp -d "$HOME/Applications/.dualcodex.XXXXXXXX")"
trap 'rm -rf -- "$staging"' EXIT
app="$staging/DualChatGPT.app"
cp -cR "$source_app" "$app"

plist="$app/Contents/Info.plist"
plutil -replace CFBundleIdentifier -string local.dualcodex.side "$plist"
plutil -replace CFBundleDisplayName -string 'DualChatGPT' "$plist"
plutil -replace CFBundleName -string 'DualChatGPT' "$plist"
plutil -replace CFBundleExecutable -string DualCodex "$plist"
plutil -replace DualCodexHome -string "$profile/codex" "$plist"
plutil -replace DualCodexDesktopData -string "$profile/desktop" "$plist"
for key in CFBundleURLTypes CFBundleDocumentTypes CFBundleAlternateNames; do
    plutil -remove "$key" "$plist"
done
for key in SUEnableAutomaticChecks SUAllowsAutomaticUpdates SUAutomaticallyUpdate; do
    plutil -replace "$key" -bool NO "$plist"
done

if [[ -n "$icon" && "$icon" != original ]]; then
    resources="$app/Contents/Resources"
    case "$icon" in
        *.icns) cp "$icon" "$resources/DualCodex.icns" ;;
        *.png)
            iconset="$staging/DualCodex.iconset"
            mkdir "$iconset"
            for size in 16 32 128 256 512; do
                double=$((size * 2))
                sips -z "$size" "$size" "$icon" --out "$iconset/icon_${size}x${size}.png" >/dev/null
                sips -z "$double" "$double" "$icon" --out "$iconset/icon_${size}x${size}@2x.png" >/dev/null
            done
            iconutil -c icns "$iconset" -o "$resources/DualCodex.icns"
            ;;
        *) printf 'Use a square PNG or an ICNS icon.\n' >&2; exit 2 ;;
    esac
    plutil -remove CFBundleIconName "$plist"
    plutil -replace CFBundleIconFile -string DualCodex.icns "$plist"
    cp "$source_dir/DockIcon.swift" "$staging/main.swift"
    cat >> "$staging/main.swift" <<'SWIFT'
let resources = URL(fileURLWithPath: CommandLine.arguments[1])
let file = URL(fileURLWithPath: CommandLine.arguments[2])
var metadata = try PropertyListSerialization.propertyList(from: Data(contentsOf: file), format: nil) as! [String: Any]
try configureDock(resources: resources, icon: resources.appendingPathComponent("DualCodex.icns"), info: &metadata)
try PropertyListSerialization.data(fromPropertyList: metadata, format: .xml, options: 0).write(to: file, options: .atomic)
SWIFT
    /usr/bin/swift "$staging/main.swift" "$resources" "$plist"
fi

xcrun clang -fobjc-arc -Wall -Wextra -Werror -framework Foundation \
    -o "$app/Contents/MacOS/DualCodex" "$source_dir/launch.m"
codesign --force --sign - --identifier local.dualcodex.side "$app/Contents/MacOS/ChatGPT"
codesign --force --sign - "$app"
codesign --verify --test-requirement '=identifier "local.dualcodex.side"' "$app/Contents/MacOS/ChatGPT"
codesign --verify --deep --strict "$app"

mkdir -p "$profile/codex" "$profile/desktop"
if [[ -n "${previous:-}" ]]; then
    /usr/bin/swift - "$app" "$target_app" "$previous" <<'SWIFT'
import AppKit
let args = CommandLine.arguments
let target = args[2]
let info = try FileManager.default.attributesOfItem(atPath: target)
guard NSRunningApplication.runningApplications(withBundleIdentifier: "local.dualcodex.side").isEmpty,
      (info[.systemFileNumber] as? NSNumber)?.stringValue == args[3] else {
    print("请退出 DualChatGPT 并确认副本未被其他操作更新后再试。")
    exit(1)
}
guard renamex_np(args[1], target, UInt32(RENAME_SWAP)) == 0 else {
    perror("更新失败")
    exit(1)
}
NSWorkspace.shared.noteFileSystemChanged(target)
SWIFT
else
    /bin/mv -n "$app" "$target_app"
    [[ ! -e "$app" ]] || exit 1
fi
printf '%s\n' "$target_app"

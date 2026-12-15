import AppKit
import CryptoKit

private func isAppIconCatalog(_ catalog: URL) -> Bool {
    let tool = Process()
    let output = Pipe()
    tool.executableURL = URL(fileURLWithPath: "/usr/bin/assetutil")
    tool.arguments = ["--info", catalog.path]
    tool.standardOutput = output
    tool.standardError = FileHandle.nullDevice
    do {
        try tool.run()
        let data = output.fileHandleForReading.readDataToEndOfFile()
        tool.waitUntilExit()
        guard tool.terminationStatus == 0,
              let entries = try JSONSerialization.jsonObject(with: data) as? [[String: Any]] else { return false }
        let assets = entries.filter { $0["AssetType"] != nil }
        return assets.contains { $0["Name"] as? String == "Icon" } && assets.allSatisfy { entry in
            guard let name = entry["Name"] as? String else { return false }
            return name == "Icon" || name.hasPrefix("Icon/") || name.hasPrefix("Icon_Assets/")
                || entry["AssetType"] as? String == "PackedImage"
        }
    } catch {
        return false
    }
}

// ChatGPT also loads alternate Dock assets at launch and on appearance changes.
func configureDock(resources: URL, icon: URL?, info: inout [String: Any]) throws {
    let files = FileManager.default
    let saved = resources.appendingPathComponent("DualOriginalIcons")
    let names = ["icon-chatgpt.png", "icon-codex-light.png", "icon-codex-dark-color.png",
                 "icon-space-light.png", "icon-space-dark.png", "icon-codex.bundle", "icon-space.bundle"]
    let catalog = resources.appendingPathComponent("Assets.car")
    let fallbackName = "electron.icns"
    // Give IconServices a new resource URL for each distinct image.
    if let previous = info.removeValue(forKey: "DualCachedIconFile") as? String,
       previous.hasPrefix("DualTheme-"), previous.hasSuffix(".icns"), !previous.contains("/") {
        let old = resources.appendingPathComponent(previous)
        if files.fileExists(atPath: old.path) { try files.removeItem(at: old) }
    }
    if let icon {
        let contents = try Data(contentsOf: icon)
        let digest = SHA256.hash(data: contents).prefix(10).map { String(format: "%02x", $0) }.joined()
        let name = "DualTheme-" + digest + ".icns"
        try contents.write(to: resources.appendingPathComponent(name), options: .atomic)
        info["CFBundleIconFile"] = name
        info["DualCachedIconFile"] = name
        try files.createDirectory(at: saved, withIntermediateDirectories: true)
        let savedCatalog = saved.appendingPathComponent(catalog.lastPathComponent)
        if files.fileExists(atPath: catalog.path), !files.fileExists(atPath: savedCatalog.path),
           isAppIconCatalog(catalog) {
            try files.moveItem(at: catalog, to: savedCatalog)
        }
        let fallback = resources.appendingPathComponent(fallbackName)
        let savedFallback = saved.appendingPathComponent(fallbackName)
        if files.fileExists(atPath: fallback.path), !files.fileExists(atPath: savedFallback.path) {
            try files.moveItem(at: fallback, to: savedFallback)
        }
        if files.fileExists(atPath: savedFallback.path) {
            try contents.write(to: fallback, options: .atomic)
        }
        let png = saved.appendingPathComponent("theme.png")
        let converter = Process()
        converter.executableURL = URL(fileURLWithPath: "/usr/bin/sips")
        converter.arguments = ["-s", "format", "png", icon.path, "--out", png.path]
        converter.standardOutput = FileHandle.nullDevice
        try converter.run()
        converter.waitUntilExit()
        guard converter.terminationStatus == 0, NSImage(contentsOf: png)?.isValid == true else {
            throw NSError(domain: "DockIcon", code: 1, userInfo: [NSLocalizedDescriptionKey: "无法生成 Dock 图标。"])
        }
        let data = try Data(contentsOf: png)
        try files.removeItem(at: png)
        for name in names {
            let active = resources.appendingPathComponent(name)
            let previous = saved.appendingPathComponent(name)
            if files.fileExists(atPath: active.path), !files.fileExists(atPath: previous.path) {
                try files.moveItem(at: active, to: previous)
            }
            if name.hasSuffix(".png"), files.fileExists(atPath: previous.path) {
                try data.write(to: active, options: .atomic)
            }
        }
        for name in names where name.hasSuffix(".png") {
            let active = resources.appendingPathComponent(name)
            guard try Data(contentsOf: active) == data else {
                throw NSError(domain: "DockIcon", code: 2, userInfo: [NSLocalizedDescriptionKey: "运行时图标校验失败。"])
            }
        }
        if let plugin = info.removeValue(forKey: "NSDockTilePlugIn") {
            info["DualOriginalDockPlugin"] = plugin
        }
    } else if files.fileExists(atPath: saved.path) {
        for name in names + [catalog.lastPathComponent, fallbackName] {
            let active = resources.appendingPathComponent(name)
            let previous = saved.appendingPathComponent(name)
            guard files.fileExists(atPath: previous.path) else { continue }
            if files.fileExists(atPath: active.path) { try files.removeItem(at: active) }
            try files.moveItem(at: previous, to: active)
        }
        if let plugin = info.removeValue(forKey: "DualOriginalDockPlugin") {
            info["NSDockTilePlugIn"] = plugin
        }
        try files.removeItem(at: saved)
    }
}
